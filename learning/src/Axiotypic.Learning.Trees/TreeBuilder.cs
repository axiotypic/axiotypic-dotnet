// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning.Trees;

// A leaf owns a slice of the row indices. Splitting a leaf leaves every other slice and its best cut valid.
internal sealed class TreeBuilder
{
    private readonly RegressionTreeRegressor _plan;
    private readonly ParallelOptions _workers;
    private readonly int[] _rows;
    private readonly int[] _scratch;
    private readonly double[] _targets;
    private readonly double[] _centered;
    private readonly int _power;
    private readonly double _l1;
    private readonly double _minGain;
    private readonly List<TreeNode> _nodes = [];
    private readonly PriorityQueue<Leaf, (double Gain, int Column, int Cut, int Node)> _queue = new();
    private BinnedColumn[] _columns = [];
    private Split[] _splits = [];

    internal TreeBuilder(RegressionTreeRegressor plan, ReadOnlySpan<double> targets, ParallelOptions workers)
    {
        _plan = plan;
        _workers = workers;
        _rows = new int[targets.Length];
        _scratch = new int[targets.Length];
        _targets = new double[targets.Length];
        _centered = new double[targets.Length];

        // Keep squared gains in range for both tiny and large targets. L1 scales like a target,
        // L2 like a count, and the gain like the square of a target.
        var largest = Math.Abs(TensorPrimitives.MaxMagnitude(targets));
        _power = largest == 0 ? 0 : Math.ILogB(largest);
        _l1 = Math.ScaleB(plan.L1Penalty, -_power);
        _minGain = Math.ScaleB(plan.MinGain, -2 * _power);
        for (var i = 0; i < targets.Length; i++)
        {
            _rows[i] = i;
            _targets[i] = Math.ScaleB(targets[i], -_power);
        }
    }

    internal RegressionTreeModel Fit(in ReadOnlyTensorSpan<double> features)
    {
        var width = (int)features.Lengths[1];
        var count = _rows.Length;
        if (_plan.MaxLeaves > 1 && CanSplit(count, 0))
        {
            _columns = BinnedColumn.Create(features, _workers);
            _splits = new Split[width];
        }

        AddLeaf(0, count, 0, _columns.Length > 0);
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
            };

            var more = (_nodes.Count / 2) + 2 < _plan.MaxLeaves;
            AddLeaf(leaf.Start, split.LeftCount, leaf.Depth + 1, more);
            AddLeaf(left, node.Rows - split.LeftCount, leaf.Depth + 1, more);
            if (!more)
            {
                break;
            }
        }

        return new RegressionTreeModel(width, [.. _nodes]);
    }

    private bool CanSplit(int count, int depth) => count / 2 >= _plan.MinRowsPerLeaf && depth < _plan.MaxDepth;

    private void AddLeaf(int start, int count, int depth, bool search)
    {
        _workers.CancellationToken.ThrowIfCancellationRequested();
        var index = _nodes.Count;
        var first = _targets[_rows[start]];
        var constant = true;
        var sum = 0.0;
        var correction = 0.0;
        for (var i = start; i < start + count; i++)
        {
            var value = _targets[_rows[i]];
            constant &= value == first;
            var next = sum + value;
            correction += Math.Abs(sum) >= Math.Abs(value) ? (sum - next) + value : (value - next) + sum;
            sum = next;
        }

        var total = sum + correction;
        var prediction = constant && _l1 == 0 && _plan.L2Penalty == 0 ? first : LeafValue(total, count);
        var residual = Math.FusedMultiplyAdd(-count, prediction, sum) + correction;
        _nodes.Add(new TreeNode(count, Math.ScaleB(prediction, _power)));
        if (constant || !search || !CanSplit(count, depth))
        {
            return;
        }

        // Lay out the targets once in leaf order for sequential access in every histogram.
        for (var i = start; i < start + count; i++)
        {
            _centered[i] = _targets[_rows[i]] - prediction;
        }

        // Within a column each worker adds rows in training order. Compare the completed results
        // in column order, so a tie can never depend on the order the workers finished.
        if (_workers.MaxDegreeOfParallelism > 1 && (long)count * _columns.Length >= 32_768)
        {
            Parallel.For(0, _columns.Length, _workers, Evaluate);
        }
        else
        {
            for (var column = 0; column < _columns.Length; column++)
            {
                Evaluate(column);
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

        void Evaluate(int column)
        {
            _workers.CancellationToken.ThrowIfCancellationRequested();
            _splits[column] = BestSplit(column, start, count, total, prediction, residual);
        }
    }

    private double LeafValue(double sum, int count) =>
        Math.CopySign(Math.Max(0, Math.Abs(sum) - _l1) / (count + _plan.L2Penalty), sum);

    private Split BestSplit(int column, int start, int count, double total, double prediction, double residual)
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

        var missing = bins[BinnedColumn.Missing];
        var best = default(Split);
        var left = default(Bin);
        for (var cut = 0; cut <= data.Cuts.Length; cut++)
        {
            if (bins[cut].Count == 0)
            {
                continue;
            }

            left.Count += bins[cut].Count;
            left.Sum += bins[cut].Sum;
            if (missing.Count == 0)
            {
                Consider(left.Count, left.Sum, left.Count >= count - left.Count);
            }
            else
            {
                Consider(left.Count, left.Sum, false);
                Consider(left.Count + missing.Count, left.Sum + missing.Sum, true);
            }

            void Consider(int n, double centeredSum, bool missingLeft)
            {
                var other = count - n;
                if (n < _plan.MinRowsPerLeaf || other < _plan.MinRowsPerLeaf)
                {
                    return;
                }

                double gain;
                if (_l1 == 0 && _plan.L2Penalty == 0)
                {
                    // Between-group sum of squares. Center before summing to preserve small
                    // differences between the means of two groups with a large common offset.
                    var deviation = centeredSum - (n * (residual / count));
                    gain = deviation * deviation * ((1.0 / n) + (1.0 / other));
                }
                else
                {
                    var a = centeredSum + (n * prediction);
                    var b = total - a;
                    gain = Score(a, n) + Score(b, other) - Score(total, count);
                }

                if (gain > best.Gain)
                {
                    best = new Split(column, cut, n, missingLeft, gain);
                }
            }
        }

        return best;
    }

    private double Score(double sum, int count)
    {
        var size = Math.Max(0, Math.Abs(sum) - _l1);
        return size * (size / (count + _plan.L2Penalty));
    }

    private struct Bin
    {
        internal int Count;
        internal double Sum;
    }

    private readonly record struct Split(int Column, int Cut, int LeftCount, bool MissingLeft, double Gain);
    private readonly record struct Leaf(int Node, int Start, int Depth, Split Split);
}
