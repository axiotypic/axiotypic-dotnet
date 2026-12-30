// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning.Trees;

// A leaf owns a slice of the row indices. Splitting a leaf leaves every other slice and its best cut valid.
// One builder can fit any number of trees in turn to the same bins and weights.
//
// A row has up to two weights. The first says how many rows it stands for, and counts toward the limit on the rows of a leaf.
// The second is the curvature of its loss, which can change between trees. The tree fits the targets with the product of
// both, so a leaf without penalties is the weighted mean of its targets.
internal sealed class TreeBuilder
{
    // The smallest total curvature of a leaf, times its weights. Dividing by less would let one tree move a prediction very far.
    // LightGBM has the same default, for min_sum_hessian_in_leaf.
    internal const double MinCurvature = 0.001;

    // The spacing of doubles at 1, which bounds the relative error of one rounded operation.
    private const double Epsilon = 1.0 / (1L << 52);

    // The bound on the rounding error of a sum counts its terms. This allows for the operations before and after it, and for
    // targets that are themselves rounded, as in a boosted tree.
    private const int OtherOperations = 64;

    // The small allowance is for rounding: ten weights of 0.1 must count as one row.
    private const double RoundingAllowance = 1 - 1e-12;

    private readonly RegressionTreeRegressor _plan;
    private readonly BinnedColumn[] _columns;
    private readonly ParallelOptions _workers;
    private readonly int[] _rows;
    private readonly int[] _scratch;
    private readonly double[] _targets;
    private readonly double[] _centered;
    private readonly double[]? _weights;
    private readonly double[]? _curvatures;
    private readonly bool _isWeighted;
    private readonly double[] _scaledWeights = [];
    private readonly double[] _leafWeights = [];

    // How many rows each row stands for, if that differs from its weight in the tree and is not always 1.
    private readonly double[]? _scaledSizes;
    private readonly double[] _leafSizes = [];
    private readonly List<TreeNode> _nodes = [];
    private readonly List<int> _starts = [];
    private readonly List<CategoryBins> _sets = [];
    private readonly PriorityQueue<Leaf, (double Gain, int Column, int Cut, int Node)> _queue = new();
    private int[] _candidates = [];
    private Split[] _splits = [];
    private int _power;
    private int _weightPower;
    private double _l1;
    private double _l2;
    private double _minGain;
    private double _minSize;
    private double _minWeight;
    private double _minCategorySize;
    private double _shrinkage;

    // For the node that AddLeaf is splitting: the largest distance of a target from its center, the sum of these distances times
    // the weights, and a bound on the rounding error of a sum over its rows relative to the sizes of the terms.
    private double _largestDistance;
    private double _magnitude;
    private double _rounding;

    // Without weights every row counts once. The caller must not change the weights, which are all above 0. It writes the
    // curvatures, if any, before each fit. They are not negative.
    internal TreeBuilder(RegressionTreeRegressor plan, BinnedColumn[] columns, int rows, double[]? weights,
        ParallelOptions workers, double[]? curvatures = null)
    {
        _plan = plan;
        _columns = columns;
        _workers = workers;
        _rows = new int[rows];
        _scratch = new int[rows];
        _targets = new double[rows];
        _centered = new double[rows];
        _l2 = plan.L2Penalty;
        _minSize = plan.MinRowsPerLeaf;
        _minCategorySize = plan.Categories?.MinRows ?? 0;
        _shrinkage = plan.Categories?.Shrinkage ?? 0;
        _weights = weights;
        _curvatures = curvatures;
        _isWeighted = weights is not null || curvatures is not null;
        if (_isWeighted)
        {
            _scaledWeights = new double[rows];
            _leafWeights = new double[rows];
        }

        if (weights is not null && curvatures is not null)
        {
            _scaledSizes = new double[rows];
            _leafSizes = new double[rows];
        }
    }

    // The caller lists the rows of the next tree at the start, in increasing order. After a fit each leaf owns a slice
    // of them, and the others are unchanged.
    internal Span<int> Rows => _rows;

    // The nodes of the last tree, and where the rows of each one start. The slice of a parent holds those of its children.
    internal ReadOnlySpan<TreeNode> Nodes => CollectionsMarshal.AsSpan(_nodes);
    internal ReadOnlySpan<int> Starts => CollectionsMarshal.AsSpan(_starts);

    // A node that splits on categories has the position of its set here, plus 1.
    internal ReadOnlySpan<CategoryBins> CategorySets => CollectionsMarshal.AsSpan(_sets);

    // The columns that the tree can split on must be in increasing order, which decides ties.
    internal void Fit(ReadOnlySpan<double> targets, int count, int[] candidates)
    {
        if (_isWeighted)
        {
            ScaleWeights(_rows.AsSpan(0, count));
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
        _sets.Clear();
        _queue.Clear();
        _candidates = candidates;
        if (_splits.Length != candidates.Length)
        {
            _splits = new Split[candidates.Length];
        }

        AddLeaf(0, count, 0, _plan.MaxLeaves > 1 && candidates.Length > 0, 0, 0);
        while (_queue.TryDequeue(out var leaf, out _))
        {
            _workers.CancellationToken.ThrowIfCancellationRequested();
            var split = leaf.Split;
            var column = _columns[split.Column];
            var node = _nodes[leaf.Node];
            var left = leaf.Start;
            var right = left + split.LeftCount;
            var splitsCategories = column.Categories is not null;
            if (splitsCategories)
            {
                for (var i = leaf.Start; i < leaf.Start + node.Rows; i++)
                {
                    var row = _rows[i];
                    var code = column.Codes[row];
                    var goesLeft = split.LeftBins.Contains(code);
                    _scratch[goesLeft ? left++ : right++] = row;
                }

                _sets.Add(split.LeftBins);
            }
            else
            {
                for (var i = leaf.Start; i < leaf.Start + node.Rows; i++)
                {
                    var row = _rows[i];
                    var code = column.Codes[row];
                    var goesLeft = code == BinnedColumn.Missing ? split.MissingLeft : code <= split.Cut;
                    _scratch[goesLeft ? left++ : right++] = row;
                }
            }

            Array.Copy(_scratch, leaf.Start, _rows, leaf.Start, node.Rows);
            var threshold = splitsCategories ? 0 : split.Cut == column.Cuts.Length ? double.MaxValue : column.Cuts[split.Cut];
            _nodes[leaf.Node] = node with
            {
                Left = _nodes.Count,
                Column = split.Column,
                Threshold = threshold,
                MissingLeft = split.MissingLeft,
                Cut = splitsCategories ? (byte)0 : (byte)split.Cut,
                Gain = Math.ScaleB(split.Gain, (2 * _power) + _weightPower),
                Set = splitsCategories ? _sets.Count : 0,
            };

            var more = (_nodes.Count / 2) + 2 < _plan.MaxLeaves;
            var shrinkage = splitsCategories ? _shrinkage : 0;
            AddLeaf(leaf.Start, split.LeftCount, leaf.Depth + 1, more, leaf.Center, shrinkage);
            AddLeaf(left, node.Rows - split.LeftCount, leaf.Depth + 1, more, leaf.Center, shrinkage);
            if (!more)
            {
                break;
            }
        }
    }

    // Weights scale like a count. A row outside the tree can have a weight so much larger that all the weights in the tree would
    // be 0 beside it, so only the rows of the tree decide the scale.
    private void ScaleWeights(ReadOnlySpan<int> rows)
    {
        if (_curvatures is null)
        {
            _weightPower = Scale(_weights!, rows, _scaledWeights);
            _minSize = Math.ScaleB(_plan.MinRowsPerLeaf * RoundingAllowance, -_weightPower);
            _minCategorySize = Math.ScaleB((_plan.Categories?.MinRows ?? 0) * RoundingAllowance, -_weightPower);
        }
        else
        {
            if (_scaledSizes is not null)
            {
                var power = Scale(_weights!, rows, _scaledSizes);
                _minSize = Math.ScaleB(_plan.MinRowsPerLeaf * RoundingAllowance, -power);
                _minCategorySize = Math.ScaleB((_plan.Categories?.MinRows ?? 0) * RoundingAllowance, -power);
            }

            foreach (var row in rows)
            {
                _scaledWeights[row] = _weights is null ? _curvatures[row] : _weights[row] * _curvatures[row];
            }

            _weightPower = Scale(_scaledWeights, rows, _scaledWeights);
            _minWeight = Math.ScaleB(MinCurvature * RoundingAllowance, -_weightPower);
        }

        _l2 = Math.ScaleB(_plan.L2Penalty, -_weightPower);
        _shrinkage = Math.ScaleB(_plan.Categories?.Shrinkage ?? 0, -_weightPower);
    }

    // Multiplies the values of some rows by a power of two, so that the largest is at least 1/2 and below 1. Returns the power
    // that undoes it. The destination can be the source.
    private static int Scale(double[] values, ReadOnlySpan<int> rows, double[] destination)
    {
        var largest = 0.0;
        foreach (var row in rows)
        {
            largest = Math.Max(largest, values[row]);
        }

        // The product of a tiny weight and a tiny curvature can round to 0.
        var power = largest == 0 ? 0 : 1 + Math.ILogB(largest);
        foreach (var row in rows)
        {
            destination[row] = Math.ScaleB(values[row], -power);
        }

        return power;
    }

    // After a split on categories, the shrinkage pulls the value of the leaf toward the center of its parent. It does not affect
    // the splits of the leaf itself.
    private void AddLeaf(int start, int count, int depth, bool search, double center, double shrinkage)
    {
        _workers.CancellationToken.ThrowIfCancellationRequested();
        var index = _nodes.Count;
        var first = _targets[_rows[start]];
        var constant = true;
        var sum = 0.0;
        var correction = 0.0;
        var weight = 0.0;
        var size = 0.0;
        for (var i = start; i < start + count; i++)
        {
            var row = _rows[i];
            var value = _targets[row];
            constant &= value == first;
            if (_isWeighted)
            {
                weight += _scaledWeights[row];
                value *= _scaledWeights[row];
            }

            if (_scaledSizes is not null)
            {
                size += _scaledSizes[row];
            }

            var next = sum + value;
            correction += Math.Abs(sum) >= Math.Abs(value) ? (sum - next) + value : (value - next) + sum;
            sum = next;
        }

        if (!_isWeighted)
        {
            weight = count;
        }

        if (_scaledSizes is null)
        {
            size = _curvatures is null ? weight : count;
        }

        var total = sum + correction;
        var prediction = constant && _l1 == 0 && _l2 == 0 && weight >= _minWeight ? first : LeafValue(total, weight);
        var residual = Math.FusedMultiplyAdd(-weight, prediction, sum) + correction;
        var final = prediction;
        if (shrinkage != 0)
        {
            var fromCenter = Math.FusedMultiplyAdd(-weight, center, sum) + correction;
            final = center + Move(fromCenter, Math.Max(weight, _minWeight), center, shrinkage).Step;
        }

        _nodes.Add(new TreeNode(count, Math.ScaleB(final, _power)));
        _starts.Add(start);
        if (constant || !search || size < 2 * _minSize || weight < 2 * _minWeight || depth >= _plan.MaxDepth)
        {
            return;
        }

        // Lay out the targets once in leaf order for sequential access in every histogram.
        var (largest, magnitude) = (0.0, 0.0);
        for (var i = start; i < start + count; i++)
        {
            var value = _targets[_rows[i]] - prediction;
            var distance = Math.Abs(value);
            largest = distance > largest ? distance : largest;
            if (_isWeighted)
            {
                _leafWeights[i] = _scaledWeights[_rows[i]];
                value *= _leafWeights[i];
                distance *= _leafWeights[i];
            }

            _centered[i] = value;
            magnitude += distance;
        }

        if (_isWeighted)
        {
            // Each product of a weight and a target was rounded before the total. Far from 0, that error can hide the small
            // differences between the targets of this node, so add up the centered ones instead.
            residual = Stats.SumChecked<double>(_centered.AsSpan(start, count), SummationCompensation.KahanBabushkaNeumaier);
        }

        // One rounded operation has a relative error of at most half the spacing at 1. Adding numbers one at a time multiplies that
        // by at most about their count, relative to the sum of their sizes (N. J. Higham, https://doi.org/10.1137/0914050).
        _largestDistance = largest;
        _magnitude = magnitude;
        _rounding = (count + OtherOperations) * (Epsilon / 2);

        if (_scaledSizes is not null)
        {
            for (var i = start; i < start + count; i++)
            {
                _leafSizes[i] = _scaledSizes[_rows[i]];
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
            if (best.LosesTo(split.Gain, split.GainError))
            {
                best = split;
            }
        }

        if (best.Gain - best.GainError > _minGain)
        {
            _queue.Enqueue(new Leaf(index, start, depth, prediction, best), (-Rank(best.Gain), best.Column, best.Cut, index));
        }

        void Evaluate(int candidate)
        {
            _workers.CancellationToken.ThrowIfCancellationRequested();
            var column = _candidates[candidate];
            _splits[candidate] = _columns[column].Categories is null
                ? BestSplit(column, start, count, weight, total, prediction, residual)
                : BestCategorySplit(column, start, count, weight, prediction, residual);
        }
    }

    // Two leaves often have equal gains that round differently. A margin for error cannot order a queue, because the first of three
    // gains can be within it of the second, and the second of the third, but not the first of the third. Drop the last 16 bits of a
    // gain instead, so that the column, the cut and the node decide a tie.
    private static double Rank(double gain) =>
        BitConverter.Int64BitsToDouble((BitConverter.DoubleToInt64Bits(gain) + 0x8000) & ~0xFFFFL);

    // Only a tree without splits can have less weight than the limit.
    private double LeafValue(double sum, double weight) =>
        Math.CopySign(Math.Max(0, Math.Abs(sum) - _l1) / (Math.Max(weight, _minWeight) + _l2), sum);

    // Finds the best step from the center to the value of one side, and how much it lowers the penalized error. The sum is that of
    // the distances from the center. For a center c that is not negative, the step d minimizes
    // (weight + L2 + shrinkage) d² - 2 slope d + 2 L1 (|c + d| - c), and a negative one is its mirror image.
    // The shrinkage only divides, so a large one cannot hide the other terms.
    private (double Step, double Gain) Move(double centeredSum, double weight, double center, double shrinkage)
    {
        var sign = center < 0 ? -1.0 : 1.0;
        var distance = Math.Abs(center);
        var slope = (sign * centeredSum) - (_l2 * distance);
        var curvature = weight + _l2 + shrinkage;
        var step = (slope - _l1) / curvature;
        if (step >= -distance)
        {
            return (sign * step, (slope - _l1) * step);
        }

        // The value changes its sign, or L1 holds it at 0.
        step = (slope + _l1) / curvature;
        return step < -distance ? (sign * step, ((slope + _l1) * step) + (4 * _l1 * distance))
            : (-center, distance * ((2 * (_l1 - slope)) - (curvature * distance)));
    }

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

        Span<double> binWeights = _isWeighted ? stackalloc double[BinnedColumn.Missing + 1] : [];
        Span<(double Weight, double Sum)> right = _isWeighted ? stackalloc (double, double)[data.Cuts.Length + 1] : [];
        if (_isWeighted)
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

        Span<double> binSizes = _scaledSizes is null ? [] : stackalloc double[BinnedColumn.Missing + 1];
        Span<double> rightSizes = _scaledSizes is null ? [] : stackalloc double[data.Cuts.Length + 1];
        if (_scaledSizes is not null)
        {
            binSizes.Clear();
            for (var i = start; i < start + count; i++)
            {
                binSizes[codes[_rows[i]]] += _leafSizes[i];
            }

            rightSizes[^1] = 0;
            for (var i = data.Cuts.Length; i > 0; i--)
            {
                rightSizes[i - 1] = rightSizes[i] + binSizes[i];
            }
        }

        var missing = bins[BinnedColumn.Missing];
        var missingWeight = _isWeighted ? binWeights[BinnedColumn.Missing] : missing.Count;
        var missingSize = _scaledSizes is not null ? binSizes[BinnedColumn.Missing]
            : _curvatures is null ? missingWeight : missing.Count;
        var hasPenalty = _l1 != 0 || _l2 != 0;
        var whole = hasPenalty ? Score(total, weight, prediction) : default;
        var best = default(Split);
        var left = default(Bin);
        var leftWeight = 0.0;
        var leftSize = 0.0;
        for (var cut = 0; cut <= data.Cuts.Length; cut++)
        {
            if (bins[cut].Count == 0)
            {
                continue;
            }

            left.Count += bins[cut].Count;
            left.Sum += bins[cut].Sum;
            var rightCount = count - left.Count - missing.Count;
            leftWeight = _isWeighted ? leftWeight + binWeights[cut] : left.Count;
            var (rightWeight, rightSum) = _isWeighted ? right[cut] : (rightCount, 0.0);
            double rightSize;
            if (_scaledSizes is not null)
            {
                leftSize += binSizes[cut];
                rightSize = rightSizes[cut];
            }
            else
            {
                (leftSize, rightSize) = _curvatures is null ? (leftWeight, rightWeight) : (left.Count, rightCount);
            }

            if (missing.Count == 0)
            {
                if (leftSize >= _minSize && rightSize >= _minSize)
                {
                    Consider(left.Count, leftWeight, left.Sum, rightWeight, rightSum, leftSize >= rightSize);
                }

                continue;
            }

            if (leftSize >= _minSize && rightSize + missingSize >= _minSize)
            {
                Consider(left.Count, leftWeight, left.Sum, rightWeight + missingWeight, rightSum + missing.Sum, false);
            }

            if (leftSize + missingSize >= _minSize && rightSize >= _minSize)
            {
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
                double error;
                if (!hasPenalty)
                {
                    // Between-group sum of squares. Center before summing to preserve small
                    // differences between the means of two groups with a large common offset.
                    var (sum, size) = _isWeighted && other < n ? (otherSum, other) : (centeredSum, n);
                    var deviation = sum - (size * (residual / weight));

                    // A scaled weight can be too small to invert or to square the deviation first.
                    var slope = (deviation / n) + (deviation / other);
                    gain = deviation * slope;
                    error = 2 * Math.Abs(slope) * SumError(size);
                }
                else
                {
                    var a = centeredSum + (n * prediction);
                    var b = _isWeighted ? otherSum + (other * prediction) : total - a;
                    var (score, scoreError) = Score(a, n, prediction);
                    var (otherScore, otherError) = Score(b, other, prediction);
                    gain = score + otherScore - whole.Score;
                    error = scoreError + otherError + whole.Error;
                }

                if (best.LosesTo(gain, error))
                {
                    best = new Split(column, cut, rows, missingLeft, gain, error);
                }
            }
        }

        return best;
    }

    // Orders the categories by the mean of their targets and tries each cut in that order. Apart from the limits on rows, no other
    // set of categories has a larger gain (W. D. Fisher, https://doi.org/10.1080/01621459.1958.10501479). This also holds with
    // penalties and shrinkage, because the score of a side is a convex function of its sum and its weight. Categories with too few
    // rows go with the missing rows, which try both sides of each cut.
    //
    // The numbers of the categories must not affect the result. Every sum therefore follows an order that depends only on the
    // rows, and no cut separates categories with equal means. Such a cut has the largest gain only if the limits rule out others.
    private Split BestCategorySplit(int column, int start, int count, double weight, double prediction, double residual)
    {
        var codes = _columns[column].Codes;
        Span<Category> bins = stackalloc Category[BinnedColumn.Missing + 1];
        bins.Clear();
        for (var i = start; i < start + count; i++)
        {
            ref var bin = ref bins[codes[_rows[i]]];
            bin.Count++;
            bin.Sum += _centered[i];
            bin.Magnitude += Math.Abs(_centered[i]);
        }

        if (_isWeighted)
        {
            for (var i = start; i < start + count; i++)
            {
                bins[codes[_rows[i]]].Weight += _leafWeights[i];
            }
        }

        if (_scaledSizes is not null)
        {
            for (var i = start; i < start + count; i++)
            {
                bins[codes[_rows[i]]].Size += _leafSizes[i];
            }
        }

        var present = 0;
        var used = 0;
        for (var i = 0; i < bins.Length; i++)
        {
            var bin = bins[i];
            if (bin.Count == 0)
            {
                continue;
            }

            bin.Bin = i;
            bin.Weight = _isWeighted ? bin.Weight : bin.Count;
            bin.Size = _scaledSizes is not null ? bin.Size : _curvatures is null ? bin.Weight : bin.Count;
            bin.IsRest = i == BinnedColumn.Missing || bin.Size < _minCategorySize;
            bin.Mean = bin.Weight > 0 ? bin.Sum / bin.Weight : 0;

            bin.MeanError = bin.Weight > 0 ? (bin.Count + OtherOperations) * Epsilon * (bin.Magnitude / bin.Weight) : 0;
            bins[present++] = bin;
            used += bin.IsRest ? 0 : 1;
        }

        var best = default(Split);
        if (used == 0)
        {
            return best;
        }

        bins = bins[..present];
        bins.Sort(static (a, b) => a.CompareTo(b));
        var rest = default(Category);
        foreach (ref readonly var bin in bins[used..])
        {
            rest.Add(bin);
        }

        // Subtracting one side from the whole can lose a much lighter side, so sum the categories after each cut from the end.
        bins = bins[..used];
        Span<Category> after = stackalloc Category[used];
        after[^1] = default;
        for (var i = used - 1; i > 0; i--)
        {
            after[i - 1] = after[i];
            after[i - 1].Add(bins[i]);
        }

        var minSize = Math.Max(_minSize, _minCategorySize);
        var before = default(Category);
        for (var cut = 0; cut < used; cut++)
        {
            before.Add(bins[cut]);
            if (cut + 1 < used && bins[cut + 1].Mean - bins[cut].Mean <= bins[cut].MeanError + bins[cut + 1].MeanError)
            {
                // The means are equal, or differ by no more than rounding.
                continue;
            }

            if (rest.Count == 0)
            {
                Consider(before, after[cut], before.Size >= after[cut].Size);
                continue;
            }

            var other = after[cut];
            other.Add(rest);
            Consider(before, other, false);
            other = before;
            other.Add(rest);
            Consider(other, after[cut], true);

            void Consider(in Category left, in Category right, bool missingLeft)
            {
                if (left.Count == 0 || right.Count == 0 || left.Size < minSize || right.Size < minSize
                    || left.Weight < _minWeight || right.Weight < _minWeight)
                {
                    return;
                }

                double gain;
                double error;
                if (_l1 == 0 && _l2 == 0)
                {
                    // As in a split on numbers, with the shrinkage added to the weight of each side. The two sides are equally far
                    // from the center of the node, so take the distance from the lighter one.
                    var side = right.Weight < left.Weight ? right : left;
                    var deviation = side.Sum - (side.Weight * (residual / weight));
                    var slope = (deviation / (left.Weight + _shrinkage)) + (deviation / (right.Weight + _shrinkage));
                    gain = deviation * slope;
                    error = 2 * Math.Abs(slope) * SumError(side.Weight);
                }
                else
                {
                    // Shrinkage acts as extra rows at the prediction of the node. Without a split those rows would cost nothing.
                    // After a split both sides pay the penalties, so take off what the node paid once.
                    var (leftStep, leftGain) = Move(left.Sum, left.Weight, prediction, _shrinkage);
                    var (rightStep, rightGain) = Move(right.Sum, right.Weight, prediction, _shrinkage);
                    var distance = Math.Abs(prediction);
                    gain = leftGain + rightGain - (((2 * _l1) + (_l2 * distance)) * distance);

                    // The slope of each gain is twice its step.
                    var penalty = _l1 + (_l2 * distance);
                    error = 2 * ((Math.Abs(leftStep) * SumError(left.Weight)) + (Math.Abs(rightStep) * SumError(right.Weight))
                        + (_rounding * penalty * (Math.Abs(leftStep) + Math.Abs(rightStep) + distance)));
                }

                if (best.LosesTo(gain, error))
                {
                    best = new Split(column, cut, left.Count, missingLeft, gain, error);
                }
            }
        }

        // Start every bin on the missing side, including unseen codes and categories with too few
        // rows here. Only the categories used to choose the cut can go the other way.
        var leftBins = default(CategoryBins);
        if (best.MissingLeft)
        {
            leftBins.IncludeAll();
        }

        for (var i = 0; best.LeftCount > 0 && i < used; i++)
        {
            leftBins.Set(bins[i].Bin, i <= best.Cut);
        }

        return best with { LeftBins = leftBins };
    }

    // How much the value of a leaf lowers the penalized error compared with 0, and a bound on the rounding error of that. The sum is
    // that of the centered targets plus the prediction for every row. The slope of the score is twice the value of the leaf.
    private (double Score, double Error) Score(double sum, double weight, double prediction)
    {
        var size = Math.Max(0, Math.Abs(sum) - _l1);
        var value = size / (weight + _l2);
        return (size * value, 2 * value * (SumError(weight) + (_rounding * weight * Math.Abs(prediction))));
    }

    // A bound on the rounding error of the sum of the centered targets on one side of a split. The sizes of its terms add up to no
    // more than those of the whole node, and to no more than its weight times the largest distance from the center. The second
    // limit keeps a real difference in a side that is much lighter than the other.
    private double SumError(double weight) => _rounding * Math.Min(_magnitude, weight * _largestDistance);

    // The rows of one category in a node, or of several.
    private struct Category
    {
        internal int Bin;
        internal int Count;
        internal double Sum;
        internal double Weight;
        internal double Size;
        internal double Mean;

        // The sum of the sizes of the terms in the sum, and a bound for the rounding error of the mean.
        internal double Magnitude;
        internal double MeanError;
        internal bool IsRest;

        internal void Add(in Category other)
        {
            Count += other.Count;
            Sum += other.Sum;
            Weight += other.Weight;
            Size += other.Size;
        }

        // Only categories with the same totals get as far as the bin, and then their order makes no difference.
        internal readonly int CompareTo(in Category other)
        {
            var order = IsRest.CompareTo(other.IsRest);
            order = order != 0 ? order : Mean.CompareTo(other.Mean);
            order = order != 0 ? order : Sum.CompareTo(other.Sum);
            order = order != 0 ? order : Weight.CompareTo(other.Weight);
            order = order != 0 ? order : Size.CompareTo(other.Size);
            order = order != 0 ? order : Count.CompareTo(other.Count);
            return order != 0 ? order : Bin.CompareTo(other.Bin);
        }
    }

    private struct Bin
    {
        internal int Count;
        internal double Sum;
    }

    // The gain is right to within its error, a bound on what rounding can do.
    private readonly record struct Split(int Column, int Cut, int LeftCount, bool MissingLeft, double Gain, double GainError,
        CategoryBins LeftBins = default)
    {
        // If rounding could explain the difference, the gains count as equal and the first split stays. The default split has no
        // gain, so it also stays if rounding could explain all of the other gain.
        internal bool LosesTo(double gain, double error) => gain - error > Gain + GainError;
    }

    // The center is the prediction of the leaf before any shrinkage, in the units of the scaled targets.
    private readonly record struct Leaf(int Node, int Start, int Depth, double Center, Split Split);
}
