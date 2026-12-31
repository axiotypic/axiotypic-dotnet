// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.MachineLearning.Explainability;

namespace Axiotypic.MachineLearning.Trees;

// Follows a TreeShapWalk and adds up the Shapley interaction index of each pair of chosen columns
// (Grabisch and Roubens, https://doi.org/10.1007/s001820050125). Treat the pair as one player that enters in a random
// order. A path that takes q other columns from the query and r from the reference matters when those q precede the
// pair and those r follow it. This has probability q! r! / (q + r + 1)!.
//
// The walk calls Enter, Turn and Leave at each split that adds a column to the path. A pair gets its term at the deeper
// of its two splits. That term depends on the shallower column only through its source, so three means per branch are
// enough: with both columns of the pair from the query, with one from each row, and with both from the reference.
internal sealed class PairTotals
{
    // Limits the additions between two looks at the token. One split can need one for every chosen column.
    private const int CheckInterval = 65_536;

    private readonly CancellationToken _token;
    private readonly int _size;
    private readonly int[] _inputs;
    private readonly int[] _positions;
    private readonly CompensatedTotal[] _totals;
    private readonly Means[] _branches;
    private readonly int[] _path;
    private int _count;
    private int _additions;
    private Means _means;

    // Keeps the array, so the caller must not change it later.
    internal PairTotals(int[] inputs, int width, int depth, CancellationToken token)
    {
        _token = token;
        _inputs = inputs;
        _size = inputs.Length;
        _positions = new int[width];
        _positions.AsSpan().Fill(-1);
        for (var i = 0; i < inputs.Length; i++)
        {
            ref var position = ref _positions[inputs[i]];
            if (position >= 0)
            {
                throw new ArgumentException($"Column {inputs[i]} occurs twice.", nameof(inputs));
            }

            position = i;
        }

        _totals = new CompensatedTotal[PairCount(_size)];
        _branches = new Means[depth];
        _path = new int[Math.Min(depth, _size)];
    }

    // The caller limits the size so that its square fits in an array.
    internal static long WorkspaceBytes(int size, int width, int depth) =>
        sizeof(int) * ((long)width + Math.Min(depth, size)) + Unsafe.SizeOf<CompensatedTotal>() * (long)PairCount(size)
        + Unsafe.SizeOf<Means>() * (long)depth;

    internal static int PairCount(int size) => (int)((long)size * (size - 1) / 2);

    internal bool Contains(int column) => _positions[column] >= 0;

    // A column joins the path with its value from the query.
    internal void Enter(int column)
    {
        var position = _positions[column];
        if (position >= 0)
        {
            _path[_count++] = position;
        }
    }

    internal void Reach(TreeShapWalk.Mean leaf) => _means = new Means(leaf, leaf, leaf);

    // The branch for the query is complete. The same column now takes its value from the reference.
    internal void Turn(int column, int above)
    {
        _branches[above] = _means;
        if (_positions[column] >= 0)
        {
            _path[_count - 1] = ~_path[_count - 1];
        }
    }

    // Both branches are complete. Of the columns above this one, the given number come from the query. The probability
    // of their order is q! r! / (q + r)!, times two to the power of the exponent.
    internal void Leave(int column, int above, int queries, double probability, int exponent)
    {
        var references = above - queries;
        var query = _branches[above];
        var reference = _means;
        var position = _positions[column];
        if (position >= 0)
        {
            _count--;
            if (_count > 0)
            {
                AddPairs(position, queries, references, query, reference, probability, exponent);
            }
        }

        // With m columns above that do not belong to the pair, this column precedes the pair in q + 1 of its m + 2
        // positions, where q counts those m that come from the query. No split uses a mean that its path rules out.
        _means = new Means(
            queries > 1 ? TreeShapWalk.Mean.Combine(query.Queries, reference.Queries, queries - 1, above) : default,
            queries > 0 && references > 0 ? TreeShapWalk.Mean.Combine(query.Mixed, reference.Mixed, queries, above) : default,
            references > 1 ? TreeShapWalk.Mean.Combine(query.References, reference.References, queries + 1, above) : default);
    }

    // Writes one symmetric table and clears the totals for the next query. There is one contribution for each column of
    // the model, including those that are not in the table.
    internal void Write(int row, int count, ReadOnlySpan<double> contributions, Span<double> table)
    {
        var index = 0;
        for (var second = 1; second < _size; second++)
        {
            _token.ThrowIfCancellationRequested();
            for (var first = 0; first < second; first++, index++)
            {
                // Each cell gets half. Halving the terms instead could round small ones to zero. Twice the count fits in
                // an int, because a model with pairs reads at least two nodes per reference row and an int limits those.
                var value = _totals[index].DivideBy(2 * count);
                table[first * _size + second] = CheckFinite(value, row, first, second);
                table[second * _size + first] = value;
            }
        }

        _totals.AsSpan().Clear();
        for (var input = 0; input < _size; input++)
        {
            _token.ThrowIfCancellationRequested();
            var rest = new CompensatedTotal();
            rest.Add(contributions[_inputs[input]]);
            var cells = table.Slice(input * _size, _size);
            for (var other = 0; other < _size; other++)
            {
                if (other != input)
                {
                    rest.Add(-cells[other]);
                }
            }

            cells[input] = CheckFinite(rest.DivideBy(1), row, input, input);
        }
    }

    private static double CheckFinite(double value, int row, int first, int second) => double.IsFinite(value) ? value
        : throw new OverflowException($"Interaction outside the double range for query row {row}, cell ({first}, {second}).");

    private void AddPairs(int position, int queries, int references, in Means query, in Means reference,
        double probability, int exponent)
    {
        if (exponent != 0)
        {
            // The walk scales a tiny probability up, so it can exceed one. Bring it back below one before multiplying.
            probability = Math.ScaleB(probability, -32);
            exponent += 32;
        }

        // A change that needs one column from each row lowers the interaction.
        var above = queries > 0
            ? new Change(query.Queries, reference.Mixed, probability / queries, exponent) : default;
        var below = references > 0
            ? new Change(reference.References, query.Mixed, probability / references, exponent) : default;
        foreach (var entry in _path.AsSpan(0, _count))
        {
            // A complement marks a column that takes its value from the reference.
            var other = entry < 0 ? ~entry : entry;
            var (first, second) = other < position ? (other, position) : (position, other);
            ref var total = ref _totals[PairCount(second) + first];
            if (entry < 0)
            {
                below.AddTo(ref total);
            }
            else
            {
                above.AddTo(ref total);
            }
        }

        _additions += _count;
        if (_additions >= CheckInterval)
        {
            _token.ThrowIfCancellationRequested();
            _additions = 0;
        }
    }

    // Branch means given that the two columns of a pair both come from the query, one from each row, or both from the
    // reference.
    private readonly record struct Means(TreeShapWalk.Mean Queries, TreeShapWalk.Mean Mixed, TreeShapWalk.Mean References);

    // A weighted gain minus a weighted loss. The subtraction waits for the running total, which keeps what each addition
    // rounds away. For example, 1e16 - 1 rounds to 1e16, and another branch can then cancel all but that 1. The total
    // also has room for the difference between opposite extremes.
    private readonly struct Change
    {
        private readonly double _gain;
        private readonly double _loss;
        private readonly double _rest;

        internal Change(TreeShapWalk.Mean gain, TreeShapWalk.Mean loss, double weight, int exponent)
        {
            _gain = gain.Value * weight;
            _loss = loss.Value * weight;
            _rest = Math.FusedMultiplyAdd(gain.Value, weight, -_gain) - Math.FusedMultiplyAdd(loss.Value, weight, -_loss)
                + (gain.Remainder - loss.Remainder) * weight;
            if (exponent != 0)
            {
                _gain = Math.ScaleB(_gain, exponent);
                _loss = Math.ScaleB(_loss, exponent);
                _rest = Math.ScaleB(_rest, exponent);
            }
        }

        internal void AddTo(ref CompensatedTotal total)
        {
            total.Add(_gain);
            total.Add(-_loss);
            if (_rest != 0)
            {
                total.Add(_rest);
            }
        }
    }
}
