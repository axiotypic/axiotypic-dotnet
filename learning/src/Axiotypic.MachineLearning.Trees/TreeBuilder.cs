// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

// A leaf owns a slice of the row indices. Splitting a leaf leaves every other slice and its best cut valid.
// One builder can fit any number of trees in turn to the same bins and weights.
internal sealed class TreeBuilder
{
    private readonly RegressionTreeRegressor _plan;
    private readonly BinnedColumn[] _columns;
    private readonly ParallelOptions _workers;
    private readonly int[] _rows;
    private readonly int[] _scratch;
    private readonly double[] _targets;
    private readonly double[] _centered;
    private readonly double[]? _weights;
    private readonly double[] _scaledWeights = [];
    private readonly double[] _leafWeights = [];
    private readonly List<TreeNode> _nodes = [];
    private readonly List<int> _starts = [];
    private readonly PriorityQueue<Leaf, (double Gain, int Column, int Cut, int Node)> _queue = new();
    private int[] _candidates = [];
    private Split[] _splits = [];
    private int _power;
    private int _weightPower;
    private double _l1;
    private double _l2;
    private double _minGain;
    private double _minWeight;

    // Without weights every row counts once. The caller must not change the weights, which are all above 0.
    internal TreeBuilder(RegressionTreeRegressor plan, BinnedColumn[] columns, int rows, double[]? weights,
        ParallelOptions workers)
    {
        _plan = plan;
        _columns = columns;
        _workers = workers;
        _rows = new int[rows];
        _scratch = new int[rows];
        _targets = new double[rows];
        _centered = new double[rows];
        _l2 = plan.L2Penalty;
        _minWeight = plan.MinRowsPerLeaf;
        _weights = weights;
        if (weights is not null)
        {
            _scaledWeights = new double[rows];
            _leafWeights = new double[rows];
        }
    }

    // The caller lists the rows of the next tree at the start, in increasing order. After a fit each leaf owns a slice
    // of them, and the others are unchanged.
    internal Span<int> Rows => _rows;

    // The nodes of the last tree, and where the rows of each one start. The slice of a parent holds those of its children.
    internal ReadOnlySpan<TreeNode> Nodes => CollectionsMarshal.AsSpan(_nodes);
    internal ReadOnlySpan<int> Starts => CollectionsMarshal.AsSpan(_starts);

    // The columns that the tree can split on must be in increasing order, which decides ties.
    internal void Fit(ReadOnlySpan<double> targets, int count, int[] candidates)
    {
        if (_weights is not null)
        {
            ScaleWeights(_weights, _rows.AsSpan(0, count));
        }

        // Keep squared gains in range for both tiny and large targets. L1 scales like a target times a weight,
        // and the gain like the square of a target times a weight. As for the weights, only the rows of this tree decide
        // the scale.
        var rows = _rows.AsSpan(0, count);
        var largest = 0.0;
        foreach (var row in rows)
        {
            largest = Math.Max(largest, Math.Abs(targets[row]));
        }

        _power = largest == 0 ? 0 : Math.ILogB(largest);
        _l1 = Math.ScaleB(_plan.L1Penalty, -_power - _weightPower);
        _minGain = Math.ScaleB(_plan.MinGain, (-2 * _power) - _weightPower);
        foreach (var row in rows)
        {
            _targets[row] = Math.ScaleB(targets[row], -_power);
        }

        _nodes.Clear();
        _starts.Clear();
        _queue.Clear();
        _candidates = candidates;
        if (_splits.Length != candidates.Length)
        {
            _splits = new Split[candidates.Length];
        }

        AddLeaf(0, count, 0, _plan.MaxLeaves > 1 && candidates.Length > 0);
        while (_queue.TryDequeue(out var leaf, out _))
        {
            _workers.CancellationToken.ThrowIfCancellationRequested();
            var split = leaf.Split;
            var column = _columns[split.Column];
            var node = _nodes[leaf.Node];
            var left = leaf.Start;
            var right = left + split.LeftCount;
            for (var i = leaf.Start; i < leaf.Start + node.Rows; i++)
            {
                var row = _rows[i];
                var code = column.Codes[row];
                var goesLeft = code == BinnedColumn.Missing ? split.MissingLeft : code <= split.Cut;
                _scratch[goesLeft ? left++ : right++] = row;
            }

            Array.Copy(_scratch, leaf.Start, _rows, leaf.Start, node.Rows);
            var threshold = split.Cut == column.Cuts.Length ? double.MaxValue : column.Cuts[split.Cut];
            _nodes[leaf.Node] = node with
            {
                Left = _nodes.Count,
                Column = split.Column,
                Threshold = threshold,
                MissingLeft = split.MissingLeft,
                Cut = (byte)split.Cut,
                Gain = Math.ScaleB(split.Gain, (2 * _power) + _weightPower),
            };

            var more = (_nodes.Count / 2) + 2 < _plan.MaxLeaves;
            AddLeaf(leaf.Start, split.LeftCount, leaf.Depth + 1, more);
            AddLeaf(left, node.Rows - split.LeftCount, leaf.Depth + 1, more);
            if (!more)
            {
                break;
            }
        }
    }

    // Weights scale like a count. The largest one in the tree becomes at least 1/2 and below 1. A row outside the tree can have a
    // weight so much larger that all the weights in the tree would be 0 beside it.
    private void ScaleWeights(double[] weights, ReadOnlySpan<int> rows)
    {
        var largest = 0.0;
        foreach (var row in rows)
        {
            largest = Math.Max(largest, weights[row]);
        }

        _weightPower = 1 + Math.ILogB(largest);
        foreach (var row in rows)
        {
            _scaledWeights[row] = Math.ScaleB(weights[row], -_weightPower);
        }

        // The small allowance is for rounding: ten weights of 0.1 must count as one row.
        _minWeight = Math.ScaleB(_plan.MinRowsPerLeaf * (1 - 1e-12), -_weightPower);
        _l2 = Math.ScaleB(_plan.L2Penalty, -_weightPower);
    }

    private void AddLeaf(int start, int count, int depth, bool search)
    {
        _workers.CancellationToken.ThrowIfCancellationRequested();
        var index = _nodes.Count;
        var first = _targets[_rows[start]];
        var constant = true;
        var sum = 0.0;
        var correction = 0.0;
        var weight = 0.0;
        for (var i = start; i < start + count; i++)
        {
            var row = _rows[i];
            var value = _targets[row];
            constant &= value == first;
            if (_weights is not null)
            {
                weight += _scaledWeights[row];
                value *= _scaledWeights[row];
            }

            var next = sum + value;
            correction += Math.Abs(sum) >= Math.Abs(value) ? (sum - next) + value : (value - next) + sum;
            sum = next;
        }

        if (_weights is null)
        {
            weight = count;
        }

        var total = sum + correction;
        var prediction = constant && _l1 == 0 && _l2 == 0 ? first : LeafValue(total, weight);
        var residual = Math.FusedMultiplyAdd(-weight, prediction, sum) + correction;
        _nodes.Add(new TreeNode(count, Math.ScaleB(prediction, _power)));
        _starts.Add(start);
        if (constant || !search || weight < 2 * _minWeight || depth >= _plan.MaxDepth)
        {
            return;
        }

        // Lay out the targets once in leaf order for sequential access in every histogram.
        for (var i = start; i < start + count; i++)
        {
            _centered[i] = _targets[_rows[i]] - prediction;
        }

        if (_weights is not null)
        {
            for (var i = start; i < start + count; i++)
            {
                _leafWeights[i] = _scaledWeights[_rows[i]];
                _centered[i] *= _leafWeights[i];
            }
        }

        // Within a column each worker adds rows in training order. Compare the completed results
        // in column order, so a tie can never depend on the order the workers finished.
        if (_workers.MaxDegreeOfParallelism > 1 && (long)count * _candidates.Length >= 32_768)
        {
            Parallel.For(0, _candidates.Length, _workers, Evaluate);
        }
        else
        {
            for (var i = 0; i < _candidates.Length; i++)
            {
                Evaluate(i);
            }
        }

        var best = _splits[0];
        foreach (var split in _splits)
        {
            if (split.Gain > best.Gain)
            {
                best = split;
            }
        }

        if (best.Gain > _minGain)
        {
            _queue.Enqueue(new Leaf(index, start, depth, best), (-best.Gain, best.Column, best.Cut, index));
        }

        void Evaluate(int candidate)
        {
            _workers.CancellationToken.ThrowIfCancellationRequested();
            _splits[candidate] = BestSplit(_candidates[candidate], start, count, weight, total, prediction, residual);
        }
    }

    private double LeafValue(double sum, double weight) =>
        Math.CopySign(Math.Max(0, Math.Abs(sum) - _l1) / (weight + _l2), sum);

    // The weight is the number of rows if every row counts once.
    private Split BestSplit(int column, int start, int count, double weight, double total, double prediction, double residual)
    {
        var data = _columns[column];
        var codes = data.Codes;
        Span<Bin> bins = stackalloc Bin[BinnedColumn.Missing + 1];
        bins.Clear();
        for (var i = start; i < start + count; i++)
        {
            var row = _rows[i];
            ref var bin = ref bins[codes[row]];
            bin.Count++;
            bin.Sum += _centered[i];
        }

        Span<double> binWeights = _weights is null ? [] : stackalloc double[BinnedColumn.Missing + 1];
        Span<(double Weight, double Sum)> right = _weights is null ? [] : stackalloc (double, double)[data.Cuts.Length + 1];
        if (_weights is not null)
        {
            binWeights.Clear();
            for (var i = start; i < start + count; i++)
            {
                binWeights[codes[_rows[i]]] += _leafWeights[i];
            }

            // Subtracting the left child from the parent can lose a much lighter right child.
            // Sum the nonmissing bins above each cut from the right so either side can be small.
            right[^1] = default;
            for (var i = data.Cuts.Length; i > 0; i--)
            {
                right[i - 1] = (right[i].Weight + binWeights[i], right[i].Sum + bins[i].Sum);
            }
        }

        var missing = bins[BinnedColumn.Missing];
        var missingWeight = _weights is null ? missing.Count : binWeights[BinnedColumn.Missing];
        var best = default(Split);
        var left = default(Bin);
        var leftWeight = 0.0;
        for (var cut = 0; cut <= data.Cuts.Length; cut++)
        {
            if (bins[cut].Count == 0)
            {
                continue;
            }

            left.Count += bins[cut].Count;
            left.Sum += bins[cut].Sum;
            leftWeight = _weights is null ? left.Count : leftWeight + binWeights[cut];
            var (rightWeight, rightSum) = _weights is null ? (count - left.Count - missing.Count, 0.0) : right[cut];
            if (missing.Count == 0)
            {
                Consider(left.Count, leftWeight, left.Sum, rightWeight, rightSum, leftWeight >= rightWeight);
            }
            else
            {
                Consider(left.Count, leftWeight, left.Sum, rightWeight + missingWeight, rightSum + missing.Sum, false);
                Consider(left.Count + missing.Count, leftWeight + missingWeight, left.Sum + missing.Sum,
                    rightWeight, rightSum, true);
            }

            void Consider(int rows, double n, double centeredSum, double other, double otherSum, bool missingLeft)
            {
                if (n < _minWeight || other < _minWeight)
                {
                    return;
                }

                double gain;
                if (_l1 == 0 && _l2 == 0)
                {
                    // Between-group sum of squares. Center before summing to preserve small
                    // differences between the means of two groups with a large common offset.
                    var deviation = _weights is not null && other < n
                        ? otherSum - (other * (residual / weight))
                        : centeredSum - (n * (residual / weight));
                    // A scaled weight can be too small to invert or to square the deviation first.
                    gain = _weights is null ? deviation * deviation * ((1.0 / n) + (1.0 / other))
                        : deviation * (deviation / n + deviation / other);
                }
                else
                {
                    var a = centeredSum + (n * prediction);
                    var b = _weights is null ? total - a : otherSum + (other * prediction);
                    gain = Score(a, n) + Score(b, other) - Score(total, weight);
                }

                if (gain > best.Gain)
                {
                    best = new Split(column, cut, rows, missingLeft, gain);
                }
            }
        }

        return best;
    }

    private double Score(double sum, double weight)
    {
        var size = Math.Max(0, Math.Abs(sum) - _l1);
        return size * (size / (weight + _l2));
    }

    private struct Bin
    {
        internal int Count;
        internal double Sum;
    }

    private readonly record struct Split(int Column, int Cut, int LeftCount, bool MissingLeft, double Gain);
    private readonly record struct Leaf(int Node, int Start, int Depth, Split Split);
}
