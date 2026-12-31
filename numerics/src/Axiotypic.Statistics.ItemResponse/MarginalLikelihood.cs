// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// The likelihood of the values of the items, with the ability of each person averaged out over the curve of their group.
/// </summary>
/// <remarks>
/// <para>
/// The average is a sum over equally spaced nodes. For a smooth function that falls to zero at both ends, the error of that
/// sum falls faster than any power of the spacing (https://doi.org/10.1137/130932132).
/// </para>
/// <para>
/// A person's weight at a node is the density of the curve times the chance of that person's answers. The logarithm of the
/// chance is concave, and so is that of a normal density. A walk outward from the highest node can then stop once the weight
/// is negligible. Each person needs only the nodes near their own ability.
/// </para>
/// <para>
/// People are weighed in blocks of a fixed size, and items are added up one at a time in the order of the people. The
/// result therefore does not depend on the number of threads.
/// </para>
/// </remarks>
internal sealed class MarginalLikelihood
{
    /// <summary>
    /// How far the grid goes on each side of a normal curve, in standard deviations. A person's weights fall by a factor of
    /// more than 1e13 between 4.5, which one person in 300,000 passes, and this distance.
    /// </summary>
    internal const double Range = 9;

    // A node counts only if its weight is more than e^−40, or 4e−18, times the largest one.
    private const double Negligible = 40;
    private const int BlockSize = 64;

    // With nodes 0.75 standard errors apart, the sum over the nodes of a normal curve is wrong by about 1 in 1e15. The chance
    // of a yes has a pole at a distance of π / slope from the real line, which makes the error about e^(−2π² / 0.8), or 2e−11.
    private const double MostErrorsApart = 0.75;
    private const double MostLogOddsApart = 0.8;

    private readonly FitData _data;
    private readonly int _workers;
    private readonly int _half;
    private readonly double[] _abilities;
    private readonly double[] _logDensity;
    private readonly double[] _curveCounts;
    private readonly double[] _curveDerivatives;
    private readonly double[] _logYes;
    private readonly double[] _logNo;
    private readonly double[][] _weights;
    private readonly int[] _offsets;
    private readonly int[] _first;
    private readonly int[] _counts;
    private readonly double[] _logLikelihoods;

    /// <param name="data">The answers.</param>
    /// <param name="density">The number of nodes on each side of 0 up to <see cref="Range"/>.</param>
    /// <param name="range">The largest ability that the grid needs.</param>
    /// <param name="workers">The most threads at once, or −1 for no limit.</param>
    /// <param name="previous">
    /// The likelihood on a grid with as many nodes or half as many up to <see cref="Range"/>, and no more beyond it. It says
    /// where to look for each person.
    /// </param>
    internal MarginalLikelihood(FitData data, int density, double range, int workers, MarginalLikelihood? previous = null)
    {
        _data = data;
        _workers = workers;
        Density = density;
        _half = range <= Range ? density : checked((int)Math.Ceiling(range / Range * density));
        NodeCount = 2 * _half + 1;
        Spacing = Range / density;
        _abilities = new double[NodeCount];
        for (var node = 0; node < NodeCount; node++)
        {
            _abilities[node] = (node - _half) * Range / density;
        }

        _logDensity = new double[checked(data.GroupCounts.Length * NodeCount)];
        _curveCounts = new double[_logDensity.Length];
        _curveDerivatives = new double[2 * _logDensity.Length];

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
            var (from, to) = (0, NodeCount);
            if (previous is not null)
            {
                var ratio = density / previous.Density;
                var first = previous._first[person] - previous._half;
                from = Math.Max(0, _half + ratio * first);
                to = Math.Min(NodeCount, _half + ratio * (first + previous._counts[person] - 1) + 1);
            }

            _first[person] = from;
            _counts[person] = to - from;
        }
    }

    internal int NodeCount { get; }

    /// <summary>The number of nodes on each side of 0 up to <see cref="Range"/>.</summary>
    internal int Density { get; }

    /// <summary>The distance between two nodes.</summary>
    internal double Spacing { get; }

    /// <summary>The largest ability on the grid.</summary>
    internal double LargestAbility => _abilities[^1];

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
    internal double Evaluate(ItemValues values, AbilityCurves curves, CancellationToken cancellationToken)
    {
        for (var curve = 0; curve < curves.Count; curve++)
        {
            var density = _logDensity.AsSpan(curve * NodeCount, NodeCount);
            curves.WriteLogDensity(curve, _abilities, density);
            TensorPrimitives.Add(density, Math.Log(Spacing), density);
        }

        for (var place = 0; place < curves.FreeCount; place++)
        {
            curves.WriteDerivatives(curves.GetFreeCurve(place), _abilities,
                _curveDerivatives.AsSpan(2 * place * NodeCount, NodeCount),
                _curveDerivatives.AsSpan((2 * place + 1) * NodeCount, NodeCount));
        }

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
    internal void CountAnswers(CancellationToken cancellationToken)
    {
        Array.Clear(_curveCounts);
        for (var person = 0; person < _data.PersonCount; person++)
        {
            var counts = _curveCounts.AsSpan(_data.Groups[person] * NodeCount + _first[person], _counts[person]);
            TensorPrimitives.Add(counts, GetWeights(person), counts);
        }

        ReplicateLoop.Run(_data.ItemCount, _workers, () => this, (item, _) =>
        {
            var counts = ExpectedCounts.AsSpan(item * NodeCount, NodeCount);
            counts.Clear();
            var abilitySum = 0.0;
            for (var i = _data.ItemStarts[item]; i < _data.ItemStarts[item + 1]; i++)
            {
                var person = _data.ItemPeople[i];
                var part = counts.Slice(_first[person], _counts[person]);
                TensorPrimitives.Add(part, GetWeights(person), part);
                if (_data.ItemAnswers[i])
                {
                    abilitySum += Means[person];
                }
            }

            AbilitySums[item] = abilitySum;
        }, finish: null, progress: null, cancellationToken);
    }

    /// <summary>
    /// Whether the nodes are too far apart for the narrowest range of abilities of a person or for the steepest item.
    /// </summary>
    internal bool IsTooCoarse(double largestSlope)
    {
        var smallest = double.PositiveInfinity;
        foreach (var variance in Variances)
        {
            smallest = Math.Min(smallest, variance);
        }

        return Spacing > MostErrorsApart * Math.Sqrt(smallest) || Spacing * largestSlope > MostLogOddsApart;
    }

    /// <summary>
    /// Gets the odds against one of a person's answers, given all the others and the curve, after <see cref="Evaluate"/>.
    /// </summary>
    /// <remarks>
    /// A person's weights leave out nodes that hardly matter given all the answers. Some of these can matter given all but
    /// one, so this goes over every node.
    /// </remarks>
    /// <param name="person">The person.</param>
    /// <param name="item">The item.</param>
    /// <param name="answer">The answer that the person gave.</param>
    /// <param name="log">Room for a number for each node.</param>
    internal double GetOddsAgainst(int person, int item, bool answer, double[] log)
    {
        AddLogs(person, log, 0, NodeCount);
        var given = (answer ? _logYes : _logNo).AsSpan(item * NodeCount, NodeCount);
        var other = (answer ? _logNo : _logYes).AsSpan(item * NodeCount, NodeCount);
        var odds = 0.0;
        for (var node = 0; node < NodeCount; node++)
        {
            odds += Math.Exp(log[node] - _logLikelihoods[person] + (other[node] - given[node]));
        }

        return odds;
    }

    /// <summary>Gets the expected number of people of a curve at each node, after <see cref="CountAnswers"/>.</summary>
    internal ReadOnlySpan<double> GetCurveCounts(int curve) => _curveCounts.AsSpan(curve * NodeCount, NodeCount);

    /// <summary>
    /// Gets one of the functions of the free curves at each node, for the curves of the last <see cref="Evaluate"/>. Each
    /// free curve has two, one after the other.
    /// </summary>
    internal ReadOnlySpan<double> GetCurveDerivative(int function) =>
        _curveDerivatives.AsSpan(function * NodeCount, NodeCount);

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
        _logDensity.AsSpan(_data.Groups[person] * NodeCount + from, part.Length).CopyTo(part);
        for (var i = _data.PersonStarts[person]; i < _data.PersonStarts[person + 1]; i++)
        {
            var table = _data.PersonAnswers[i] ? _logYes : _logNo;
            TensorPrimitives.Add(part, table.AsSpan(_data.PersonItems[i] * NodeCount + from, part.Length), part);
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
