// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.MachineLearning.Explainability;

namespace Axiotypic.MachineLearning.Trees;

// Interventional TreeSHAP (Laberge and Pequignot, https://arxiv.org/abs/2209.15123).
// Keep conditional means instead of propagating weighted leaf values. This lets a very small
// probability on a deep path affect only that split's contribution, not the means at its ancestors.
internal ref struct TreeShapWalk
{
    private readonly ReadOnlySpan<TreeNode> _tree;
    private readonly ReadOnlySpan<BoostedNode> _forest;
    private readonly ReadOnlySpan<int> _roots;
    private readonly double _start;
    private readonly ReadOnlySpan<CategoryBins> _sets;
    private readonly TrainingCategories?[] _categories;
    private readonly ReadOnlyTensorSpan<double> _reference;
    private readonly ReadOnlyTensorSpan<double> _rows;
    private readonly int _limit;
    private readonly CancellationToken _token;
    private readonly Frame[] _stack;
    private readonly sbyte[] _source;
    private readonly CompensatedTotal[] _totals;
    private readonly PairTotals? _pairs;

    internal TreeShapWalk(in FittedTrees trees, ReadOnlyTensorSpan<double> reference, ReadOnlyTensorSpan<double> rows,
        int limit, CancellationToken token, PairTotals? pairs = null)
    {
        _tree = trees.Tree;
        _forest = trees.Forest;
        _roots = trees.Roots;
        _start = trees.Start;
        _sets = trees.Sets;
        // Index by column, so that a split on categories finds its codes without a search.
        _categories = _sets.IsEmpty ? [] : new TrainingCategories?[trees.Width];
        if (!_sets.IsEmpty)
        {
            foreach (var column in trees.Categories)
            {
                _categories[column.Column] = column;
            }
        }

        _reference = reference;
        _rows = rows;
        _limit = limit;
        _token = token;
        _stack = new Frame[trees.Depth];
        _source = new sbyte[trees.Width];
        _totals = new CompensatedTotal[trees.Width];
        _pairs = pairs;
    }

    internal static long WorkspaceBytes(in FittedTrees trees) =>
        (sizeof(sbyte) + Unsafe.SizeOf<CompensatedTotal>() + (trees.Sets.IsEmpty ? 0 : IntPtr.Size)) * (long)trees.Width
        + Unsafe.SizeOf<Frame>() * (long)trees.Depth;

    internal int Visits { get; private set; }

    internal double Predict(in ReadOnlyTensorSpan<double> matrix, int row)
    {
        _token.ThrowIfCancellationRequested();
        var prediction = _start;
        if (!_tree.IsEmpty)
        {
            prediction = Score(matrix, row, 0);
        }

        // Match the fitted model's order of addition, including the initial value exactly once.
        foreach (var root in _roots)
        {
            prediction += Score(matrix, row, root);
        }

        if (!double.IsFinite(prediction))
        {
            throw new OverflowException($"Nonfinite prediction at row {row}.");
        }

        return prediction;
    }

    internal void Explain(int row, int count, Span<double> destination)
    {
        if (_tree.IsEmpty && _roots.IsEmpty)
        {
            return;
        }

        for (var other = 0; other < count; other++)
        {
            if (!_tree.IsEmpty)
            {
                AddTree(0, row, other);
            }

            foreach (var root in _roots)
            {
                AddTree(root, row, other);
            }
        }

        for (var column = 0; column < destination.Length; column++)
        {
            if ((column & 1023) == 0)
            {
                _token.ThrowIfCancellationRequested();
            }

            var change = _totals[column].DivideBy(count);
            if (!double.IsFinite(change))
            {
                throw new OverflowException($"Contribution outside the double range for query row {row}, input {column}.");
            }

            destination[column] = change;
            _totals[column] = default;
        }
    }

    private double Score(in ReadOnlyTensorSpan<double> matrix, int row, int index)
    {
        var node = Visit(index);
        while (node.Left != 0)
        {
            node = Visit(Child(node, matrix[row, node.Column]));
        }

        return node.Number;
    }

    private void AddTree(int index, int row, int other)
    {
        var depth = 0;
        var queries = 0;
        var probability = 1d;
        var exponent = 0;
        while (true)
        {
            var node = Visit(index);
            if (node.Left != 0)
            {
                var column = node.Column;
                var query = Child(node, _rows[row, column]);
                var reference = Child(node, _reference[other, column]);
                if (query == reference || _source[column] != 0)
                {
                    // Repeated cuts must use the same row. Neither case adds a constraint.
                    index = _source[column] < 0 ? reference : query;
                    continue;
                }

                // Of the d columns already fixed, q must precede this one and d-q must follow it.
                // Its weight is 1 / ((d + 1) * choose(d, q)). Keep a separate exponent on deep paths.
                if (probability < 1e-150)
                {
                    probability = Math.ScaleB(probability, 512);
                    exponent -= 512;
                }

                var weight = probability / (depth + 1);
                _stack[depth++] = new Frame(column, reference, weight, exponent);
                _source[column] = 1;
                _pairs?.Enter(column);
                queries++;
                probability = weight * queries;
                index = query;
                continue;
            }

            var included = new Mean(node.Number, 0);
            var excluded = included;
            _pairs?.Reach(included);
            while (true)
            {
                if (depth == 0)
                {
                    return;
                }

                // A final leaf can leave a long path to unwind without another node visit.
                if ((depth & 1023) == 0)
                {
                    _token.ThrowIfCancellationRequested();
                }

                ref var frame = ref _stack[depth - 1];
                if (_source[frame.Column] > 0)
                {
                    frame.Included = included;
                    frame.Excluded = excluded;
                    _source[frame.Column] = -1;
                    _pairs?.Turn(frame.Column, depth - 1);
                    queries--;
                    probability = frame.Weight * (depth - queries);
                    exponent = frame.Exponent;
                    index = frame.Reference;
                    break;
                }

                _source[frame.Column] = 0;
                new Change(frame.Included, excluded, frame.Weight, frame.Exponent).AddTo(ref _totals[frame.Column]);
                _pairs?.Leave(frame.Column, depth - 1, queries, frame.Weight * depth, frame.Exponent);

                // For a query ancestor, q of the d possible positions for this column place it
                // before that ancestor. For a reference ancestor there is one more such position.
                included = Mean.Combine(frame.Included, included, queries, depth);
                excluded = Mean.Combine(frame.Excluded, excluded, queries + 1, depth);
                depth--;
            }
        }
    }

    private BoostedNode Visit(int index)
    {
        if ((Visits & 1023) == 0)
        {
            _token.ThrowIfCancellationRequested();
        }

        if (Visits == _limit)
        {
            throw new NotSupportedException($"The explanation exceeds the limit of {_limit} node visits.");
        }

        Visits++;
        if (_tree.IsEmpty)
        {
            return _forest[index];
        }

        ref readonly var node = ref _tree[index];
        return new BoostedNode(node.Left == 0 ? node.Value : node.Threshold, node.Left, node.Column, node.MissingLeft, node.Set);
    }

    // Follows the same rule as prediction. A set of categories also holds the direction for missing, pooled and new ones.
    private readonly int Child(BoostedNode node, double value)
    {
        var left = node.Set == 0 ? (double.IsNaN(value) ? node.MissingLeft : value <= node.Number)
            : _sets[node.Set - 1].Contains(_categories[node.Column]!.Encode(value));
        return left ? node.Left : node.Left + 1;
    }

    // Retain the rounding error when a branch mean lies between adjacent representable levels.
    // Centering the whole tree on a single leaf could erase differences on a distant branch.
    internal readonly record struct Mean(double Value, double Remainder)
    {
        internal static Mean Combine(Mean left, Mean right, int countLeft, int count)
        {
            if (countLeft == 0)
            {
                return right;
            }

            if (countLeft == count || left == right)
            {
                return left;
            }

            // Leave headroom for multiplication by a positive int, even at double.MaxValue.
            const double Headroom = 4294967296d;
            var scale = Math.Max(Math.Abs(left.Value), Math.Abs(right.Value)) > double.MaxValue / Headroom
                ? Headroom : 1;
            var sum = new CompensatedTotal();
            left.AddProduct(ref sum, countLeft, scale);
            right.AddProduct(ref sum, count - countLeft, scale);
            var (center, tail) = sum.Mean(count);
            return new Mean(center * scale, tail * scale);
        }

        private void AddProduct(ref CompensatedTotal sum, int count, double scale)
        {
            var value = Value / scale;
            var product = value * count;
            sum.Add(product);
            sum.Add(Math.FusedMultiplyAdd(value, count, -product) + Remainder / scale * count);
        }
    }

    // A weighted gain minus a weighted loss, with what the subtraction and the product round away. For example, 1e16 - 1
    // rounds to 1e16, and another branch can then cancel all but that 1. Subtract before weighting, so that equal means
    // add nothing. Two large products that cancel could push a small term out of the running total, and the products of
    // the smallest numbers with a weight can round to the same value.
    internal readonly struct Change
    {
        private readonly double _gain;
        private readonly double _loss;
        private readonly double _rest;

        internal Change(Mean gain, Mean loss, double weight, int exponent)
        {
            if (exponent != 0)
            {
                // The walk scales a tiny weight up, so it can exceed one. Bring it back below one before multiplying.
                weight = Math.ScaleB(weight, -32);
                exponent += 32;
            }

            var remainder = gain.Remainder - loss.Remainder;
            var difference = gain.Value - loss.Value;
            if (double.IsFinite(difference))
            {
                // Start from the larger number to recover what the subtraction lost. Knuth's TwoSum needs no comparison,
                // but it can overflow when one of the two is double.MaxValue.
                remainder += Math.Abs(gain.Value) >= Math.Abs(loss.Value)
                    ? gain.Value - difference - loss.Value : gain.Value - (loss.Value + difference);
                _gain = difference * weight;
                _rest = Math.FusedMultiplyAdd(difference, weight, -_gain) + remainder * weight;
            }
            else
            {
                // Opposite extremes can still have a finite weighted or averaged difference.
                _gain = gain.Value * weight;
                _loss = loss.Value * weight;
                _rest = Math.FusedMultiplyAdd(gain.Value, weight, -_gain) - Math.FusedMultiplyAdd(loss.Value, weight, -_loss)
                    + remainder * weight;
            }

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
            if (_loss != 0)
            {
                total.Add(-_loss);
            }

            if (_rest != 0)
            {
                total.Add(_rest);
            }
        }
    }

    // Only a split where two sources disagree for the first time needs a stack entry.
    private struct Frame(int column, int reference, double weight, int exponent)
    {
        internal readonly int Column = column;
        internal readonly int Reference = reference;
        internal readonly double Weight = weight;
        internal readonly int Exponent = exponent;
        internal Mean Included;
        internal Mean Excluded;
    }
}
