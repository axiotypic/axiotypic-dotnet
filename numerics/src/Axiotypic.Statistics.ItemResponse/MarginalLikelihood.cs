// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// The likelihood of the values of the items, with the ability of each person averaged out over a normal curve with a mean
/// of 0 and a standard deviation of 1.
/// </summary>
/// <remarks>
/// <para>
/// The average is a sum over equally spaced nodes. For a smooth function that falls to zero at both ends, the error of that
/// sum falls faster than any power of the spacing (https://doi.org/10.1137/130932132).
/// </para>
/// <para>
/// A person's weight at a node is the normal density times the chance of that person's answers. Its logarithm is concave, so
/// a walk outward from the highest node can stop once the weight is negligible. Each person then needs only the nodes near
/// their own ability.
/// </para>
/// <para>
/// People are weighed in blocks of a fixed size, and items are added up one at a time in the order of the people. The
/// result therefore does not depend on the number of threads.
/// </para>
/// </remarks>
internal sealed class MarginalLikelihood
{
    /// <summary>
    /// The largest ability on the grid. A person's weights fall by a factor of more than 1e13 between an ability of 4.5, which
    /// one person in 300,000 passes, and this one.
    /// </summary>
    internal const double Range = 9;

    // A node counts only if its weight is more than e^−40, or 4e−18, times the largest one.
    private const double Negligible = 40;
    private const int BlockSize = 64;

    private readonly FitData _data;
    private readonly int _workers;
    private readonly int _half;
    private readonly double[] _abilities;
    private readonly double[] _logDensity;
    private readonly double[] _logYes;
    private readonly double[] _logNo;
    private readonly double[][] _weights;
    private readonly int[] _offsets;
    private readonly int[] _first;
    private readonly int[] _counts;
    private readonly double[] _logLikelihoods;

    /// <param name="data">The answers.</param>
    /// <param name="half">The number of nodes on each side of 0.</param>
    /// <param name="workers">The most threads at once, or −1 for no limit.</param>
    /// <param name="coarser">The likelihood on a grid with half as many nodes, which says where to look for each person.</param>
    internal MarginalLikelihood(FitData data, int half, int workers, MarginalLikelihood? coarser = null)
    {
        _data = data;
        _workers = workers;
        _half = half;
        NodeCount = 2 * half + 1;
        Spacing = Range / half;
        _abilities = new double[NodeCount];
        _logDensity = new double[NodeCount];
        for (var node = 0; node < NodeCount; node++)
        {
            var ability = (node - half) * Range / half;
            _abilities[node] = ability;
            _logDensity[node] = Math.Log(Spacing) - 0.5 * Math.Log(2 * Math.PI) - 0.5 * ability * ability;
        }

        _logYes = new double[checked(data.ItemCount * NodeCount)];
        _logNo = new double[_logYes.Length];
        ExpectedCounts = new double[_logYes.Length];
        AbilitySums = new double[data.ItemCount];
        Means = new double[data.PersonCount];
        Variances = new double[data.PersonCount];
        _logLikelihoods = new double[data.PersonCount];
        _offsets = new int[data.PersonCount];
        _first = new int[data.PersonCount];
        _counts = new int[data.PersonCount];
        _weights = new double[(data.PersonCount + BlockSize - 1) / BlockSize][];
        Array.Fill(_weights, []);
        for (var person = 0; person < data.PersonCount; person++)
        {
            var (from, to) = coarser is null ? (0, NodeCount) : (
                Math.Max(0, 2 * coarser._first[person]),
                Math.Min(NodeCount, 2 * (coarser._first[person] + coarser._counts[person]) - 1));
            _first[person] = from;
            _counts[person] = to - from;
        }
    }

    internal int NodeCount { get; }

    internal int Half => _half;

    /// <summary>The distance between two nodes.</summary>
    internal double Spacing { get; }

    /// <summary>The ability at each node.</summary>
    internal ReadOnlySpan<double> Abilities => _abilities;

    /// <summary>
    /// For each item and node, the expected number of people at that node who answered the item. The nodes of one item are
    /// next to each other.
    /// </summary>
    internal double[] ExpectedCounts { get; }

    /// <summary>For each item, the sum of the mean abilities of the people who said yes.</summary>
    internal double[] AbilitySums { get; }

    /// <summary>The mean ability of each person, given the answers.</summary>
    internal double[] Means { get; }

    /// <summary>The variance of each person's ability, given the answers.</summary>
    internal double[] Variances { get; }

    /// <summary>Weighs the nodes for each person, and returns the logarithm of the likelihood.</summary>
    internal double Evaluate(ItemValues values, CancellationToken cancellationToken)
    {
        ReplicateLoop.Run(_data.ItemCount, _workers, () => this, (item, _) => TabulateItem(item, values),
            finish: null, progress: null, cancellationToken);
        ReplicateLoop.Run(_weights.Length, _workers, () => new double[NodeCount], WeighBlock,
            finish: null, progress: null, cancellationToken);
        var sum = 0.0;
        foreach (var value in _logLikelihoods)
        {
            sum += value;
        }

        return sum;
    }

    /// <summary>Adds up the weights of the people who answered each item, after <see cref="Evaluate"/>.</summary>
    internal void CountAnswers(CancellationToken cancellationToken) =>
        ReplicateLoop.Run(_data.ItemCount, _workers, () => this, (item, _) =>
        {
            var counts = ExpectedCounts.AsSpan(item * NodeCount, NodeCount);
            counts.Clear();
            var abilitySum = 0.0;
            for (var i = _data.ItemStarts[item]; i < _data.ItemStarts[item + 1]; i++)
            {
                var person = _data.ItemPeople[i];
                var part = counts.Slice(_first[person], _counts[person]);
                PinnedPrimitives.Add(part, GetWeights(person), part);
                if (_data.ItemAnswers[i])
                {
                    abilitySum += Means[person];
                }
            }

            AbilitySums[item] = abilitySum;
        }, finish: null, progress: null, cancellationToken);

    /// <summary>Gets a person's weights, which add up to 1, for the nodes from <see cref="GetFirstNode"/>.</summary>
    internal ReadOnlySpan<double> GetWeights(int person) =>
        _weights[person / BlockSize].AsSpan(_offsets[person], _counts[person]);

    internal int GetFirstNode(int person) => _first[person];

    private void TabulateItem(int item, ItemValues values)
    {
        var yes = _logYes.AsSpan(item * NodeCount, NodeCount);
        var no = _logNo.AsSpan(item * NodeCount, NodeCount);
        for (var node = 0; node < yes.Length; node++)
        {
            var logOdds = values.Slopes[item] * _abilities[node] + values.Intercepts[item];
            var small = -Math.Log(1 + Math.Exp(-Math.Abs(logOdds)));
            yes[node] = logOdds > 0 ? small : logOdds + small;
            no[node] = logOdds > 0 ? small - logOdds : small;
        }
    }

    private void WeighBlock(int block, double[] log)
    {
        var used = 0;
        for (var person = block * BlockSize; person < Math.Min((block + 1) * BlockSize, _data.PersonCount); person++)
        {
            var (from, to) = FindNodes(person, log);
            var count = to - from;
            if (used + count > _weights[block].Length)
            {
                // Leave room to spare, because the number of nodes changes a little from round to round.
                Array.Resize(ref _weights[block], used + count + (BlockSize - person % BlockSize) * (count + 4));
            }

            _first[person] = from;
            _counts[person] = count;
            _offsets[person] = used;
            Weigh(person, log.AsSpan(from, count), _abilities.AsSpan(from, count), _weights[block].AsSpan(used, count));
            used += count;
        }
    }

    /// <summary>Writes the logarithms of a person's weights, and returns the range of nodes that matter.</summary>
    private (int From, int To) FindNodes(int person, double[] log)
    {
        var from = _first[person];
        var to = from + _counts[person];
        AddLogs(person, log, from, to);
        while (true)
        {
            var limit = TensorPrimitives.Max(log.AsSpan(from, to - from)) - Negligible;
            var step = Math.Max(4, (to - from) / 4);
            var wider = false;
            if (from > 0 && log[from] > limit)
            {
                var start = Math.Max(0, from - step);
                AddLogs(person, log, start, from);
                from = start;
                wider = true;
            }

            if (to < NodeCount && log[to - 1] > limit)
            {
                var end = Math.Min(NodeCount, to + step);
                AddLogs(person, log, to, end);
                to = end;
                wider = true;
            }

            if (wider)
            {
                continue;
            }

            // Keep one negligible node at each end, which shows the next round that it need not look further.
            while (to - from > 1 && log[from + 1] <= limit)
            {
                from++;
            }

            while (to - from > 1 && log[to - 2] <= limit)
            {
                to--;
            }

            return (from, to);
        }
    }

    private void AddLogs(int person, double[] log, int from, int to)
    {
        var part = log.AsSpan(from, to - from);
        _logDensity.AsSpan(from, part.Length).CopyTo(part);
        for (var i = _data.PersonStarts[person]; i < _data.PersonStarts[person + 1]; i++)
        {
            var table = _data.PersonAnswers[i] ? _logYes : _logNo;
            PinnedPrimitives.Add(part, table.AsSpan(_data.PersonItems[i] * NodeCount + from, part.Length), part);
        }
    }

    private void Weigh(int person, ReadOnlySpan<double> log, ReadOnlySpan<double> abilities, Span<double> weights)
    {
        var highest = TensorPrimitives.Max(log);
        var sum = 0.0;
        for (var i = 0; i < log.Length; i++)
        {
            weights[i] = Math.Exp(log[i] - highest);
            sum += weights[i];
        }

        var mean = 0.0;
        for (var i = 0; i < log.Length; i++)
        {
            weights[i] /= sum;
            mean += weights[i] * abilities[i];
        }

        var variance = 0.0;
        for (var i = 0; i < log.Length; i++)
        {
            variance += weights[i] * (abilities[i] - mean) * (abilities[i] - mean);
        }

        _logLikelihoods[person] = highest + Math.Log(sum);
        Means[person] = mean;
        Variances[person] = variance;
    }
}
