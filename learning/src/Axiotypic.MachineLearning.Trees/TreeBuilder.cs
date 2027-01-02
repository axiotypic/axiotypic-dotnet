// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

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

    // The small allowance is for rounding: ten weights of 0.1 must count as one row.
    private const double RoundingAllowance = 1 - 1e-12;

    // Workers share the passes over the rows of a leaf in blocks of this many. The blocks also decide the order in which the sums
    // of a leaf add up, so they must not depend on the number of workers.
    private const int BlockRows = 65_536;

    private readonly RegressionTreeRegressor _plan;
    private readonly BinnedColumn[] _columns;
    private readonly ParallelOptions _workers;

    // Whether a row with each bin goes to the left at the current split.
    private readonly byte[] _goesLeft = new byte[BinnedColumn.Missing + 1];
    private readonly int[] _rows;

    // The row of the bins at each position of _rows. It is the same array if the builder uses every row of the bins.
    private readonly int[] _binRows;
    private readonly int[]? _sourceRows;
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

    // Without weights every row counts once. The caller must not change the weights, which are all above 0. It writes the
    // curvatures, if any, before each fit. They are not negative. The columns can have more rows than the builder. The source
    // rows then say which row of the columns each row of the builder is, in increasing order.
    internal TreeBuilder(RegressionTreeRegressor plan, BinnedColumn[] columns, int rows, double[]? weights,
        ParallelOptions workers, double[]? curvatures = null, int[]? sourceRows = null)
    {
        _plan = plan;
        _columns = columns;
        _workers = workers;
        _rows = new int[rows];
        _sourceRows = sourceRows;
        _binRows = sourceRows is null ? _rows : new int[rows];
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
    internal void Fit(double[] targets, int count, int[] candidates)
    {
        if (_isWeighted)
        {
            ScaleWeights(count);
        }

        // Keep squared gains in range for both tiny and large targets. L1 scales like a target times a weight,
        // and the gain like the square of a target times a weight. As for the weights, only the rows of this tree decide
        // the scale.
        var largest = FindLargest(targets, count);
        _power = largest == 0 ? 0 : Math.ILogB(largest);
        _l1 = Math.ScaleB(_plan.L1Penalty, -_power - _weightPower);
        _minGain = Math.ScaleB(_plan.MinGain, (-2 * _power) - _weightPower);
        ForBlocks(0, count, (start, end) =>
        {
            foreach (var row in _rows.AsSpan(start..end))
            {
                _targets[row] = Math.ScaleB(targets[row], -_power);
            }
        });
        FindBinRows(0, count);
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
            var splitsCategories = column.Categories is not null;
            for (var bin = 0; bin < _goesLeft.Length; bin++)
            {
                var goesLeft = splitsCategories ? split.LeftBins.Contains(bin)
                    : bin == BinnedColumn.Missing ? split.MissingLeft : bin <= split.Cut;
                _goesLeft[bin] = goesLeft ? (byte)1 : (byte)0;
            }

            if (splitsCategories)
            {
                _sets.Add(split.LeftBins);
            }

            Divide(column.Codes, leaf.Start, node.Rows, split.LeftCount);
            FindBinRows(leaf.Start, node.Rows);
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
            AddLeaf(leaf.Start + split.LeftCount, node.Rows - split.LeftCount, leaf.Depth + 1, more, leaf.Center, shrinkage);
            if (!more)
            {
                break;
            }
        }
    }

    private void FindBinRows(int start, int count)
    {
        if (_sourceRows is not { } source)
        {
            return;
        }

        ForBlocks(start, count, (from, to) =>
        {
            for (var i = from; i < to; i++)
            {
                _binRows[i] = source[_rows[i]];
            }
        });
    }

    // Moves the rows that go to the left before the others and keeps the order of both.
    private void Divide(byte[] codes, int start, int count, int leftCount)
    {
        if (count <= BlockRows)
        {
            DivideBlock(codes, start, start + count, start, start + leftCount);
        }
        else
        {
            // Count first, so that every block knows where its rows go.
            var lefts = new int[CountBlocks(count)];
            ForBlocks(start, count, (from, to) =>
            {
                var left = 0;
                for (var i = from; i < to; i++)
                {
                    left += _goesLeft[codes[_binRows[i]]];
                }

                lefts[(from - start) / BlockRows] = left;
            });
            var before = 0;
            for (var block = 0; block < lefts.Length; block++)
            {
                (lefts[block], before) = (before, before + lefts[block]);
            }

            ForBlocks(start, count, (from, to) =>
            {
                var left = lefts[(from - start) / BlockRows];
                DivideBlock(codes, from, to, start + left, from + leftCount - left);
            });
        }

        ForBlocks(start, count, (from, to) => Array.Copy(_scratch, from, _rows, from, to - from));
    }

    private void DivideBlock(byte[] codes, int from, int to, int left, int right)
    {
        for (var i = from; i < to; i++)
        {
            // Adding in place of a branch saves the many that a processor would predict wrongly.
            int goesLeft = _goesLeft[codes[_binRows[i]]];
            _scratch[goesLeft != 0 ? left : right] = _rows[i];
            left += goesLeft;
            right += 1 - goesLeft;
        }
    }

    private static int CountBlocks(int count) => (int)(((long)count + BlockRows - 1) / BlockRows);

    private void ForBlocks(int start, int count, Action<int, int> work)
    {
        var blocks = CountBlocks(count);
        if (blocks > 1 && _workers.MaxDegreeOfParallelism != 1)
        {
            Parallel.For(0, blocks, _workers, Run);
            return;
        }

        for (var block = 0; block < blocks; block++)
        {
            Run(block);
        }

        void Run(int block)
        {
            var from = start + (block * BlockRows);
            work(from, (int)Math.Min((long)start + count, (long)from + BlockRows));
        }
    }

    // The largest size of the values of the first rows.
    private double FindLargest(double[] values, int count)
    {
        var largest = new double[CountBlocks(count)];
        ForBlocks(0, count, (start, end) =>
        {
            var found = 0.0;
            foreach (var row in _rows.AsSpan(start..end))
            {
                found = Math.Max(found, Math.Abs(values[row]));
            }

            largest[start / BlockRows] = found;
        });
        return largest.Max();
    }

    // Weights scale like a count. A row outside the tree can have a weight so much larger that all the weights in the tree would
    // be 0 beside it, so only the rows of the tree decide the scale.
    private void ScaleWeights(int count)
    {
        if (_curvatures is null)
        {
            _weightPower = Scale(_weights!, count, _scaledWeights);
            _minSize = Math.ScaleB(_plan.MinRowsPerLeaf * RoundingAllowance, -_weightPower);
            _minCategorySize = Math.ScaleB((_plan.Categories?.MinRows ?? 0) * RoundingAllowance, -_weightPower);
        }
        else
        {
            if (_scaledSizes is not null)
            {
                var power = Scale(_weights!, count, _scaledSizes);
                _minSize = Math.ScaleB(_plan.MinRowsPerLeaf * RoundingAllowance, -power);
                _minCategorySize = Math.ScaleB((_plan.Categories?.MinRows ?? 0) * RoundingAllowance, -power);
            }

            ForBlocks(0, count, (start, end) =>
            {
                foreach (var row in _rows.AsSpan(start..end))
                {
                    _scaledWeights[row] = _weights is null ? _curvatures[row] : _weights[row] * _curvatures[row];
                }
            });
            _weightPower = Scale(_scaledWeights, count, _scaledWeights);
            _minWeight = Math.ScaleB(MinCurvature * RoundingAllowance, -_weightPower);
        }

        _l2 = Math.ScaleB(_plan.L2Penalty, -_weightPower);
        _shrinkage = Math.ScaleB(_plan.Categories?.Shrinkage ?? 0, -_weightPower);
    }

    // Multiplies the values of the first rows by a power of two, so that the largest is at least 1/2 and below 1. Returns the power
    // that undoes it. The destination can be the source.
    private int Scale(double[] values, int count, double[] destination)
    {
        var largest = FindLargest(values, count);

        // The product of a tiny weight and a tiny curvature can round to 0.
        var power = largest == 0 ? 0 : 1 + Math.ILogB(largest);
        ForBlocks(0, count, (start, end) =>
        {
            foreach (var row in _rows.AsSpan(start..end))
            {
                destination[row] = Math.ScaleB(values[row], -power);
            }
        });
        return power;
    }

    // After a split on categories, the shrinkage pulls the value of the leaf toward the center of its parent. It does not affect
    // the splits of the leaf itself.
    private void AddLeaf(int start, int count, int depth, bool search, double center, double shrinkage)
    {
        _workers.CancellationToken.ThrowIfCancellationRequested();
        var index = _nodes.Count;
        var first = _targets[_rows[start]];
        var totals = AddUp(start, count, (from, to) => AddBlock(from, to, first));
        var (sum, correction, weight, size) = (totals.Sum, totals.Correction, totals.Weight, totals.Size);
        var constant = totals.IsConstant;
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

        // Lay out the targets once in leaf order for sequential access in every histogram. Add up the distances from the prediction
        // rather than the targets, so that a large common offset adds no rounding error.
        var centered = AddUp(start, count, (from, to) => CenterBlock(from, to, prediction));
        var residual = centered.Sum + centered.Correction;

        // Each side of a split pays the penalties on the prediction, so take off what the node paid once. The prediction is rounded, so
        // also take off what the exact one would save.
        var paid = _l1 == 0 && _l2 == 0 ? 0
            : (((2 * _l1) + (_l2 * Math.Abs(prediction))) * Math.Abs(prediction)) + Move(residual, weight, prediction, 0).Gain;
        var whole = new Whole(weight, prediction, residual, paid, ((count / 2.0) + 64) * Epsilon, centered.Magnitude,
            centered.Largest);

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
            if (best.LosesTo(split.Gain, split.Error))
            {
                best = split;
            }
        }

        if (best.Gain - best.Error > _minGain)
        {
            _queue.Enqueue(new Leaf(index, start, depth, prediction, best), (-Rank(best.Gain), best.Column, best.Cut, index));
        }

        void Evaluate(int candidate)
        {
            _workers.CancellationToken.ThrowIfCancellationRequested();
            var column = _candidates[candidate];
            _splits[candidate] = _columns[column].Categories is null
                ? BestSplit(column, start, count, whole)
                : BestCategorySplit(column, start, count, whole);
        }
    }

    // Adds the blocks in order, so the number of workers does not affect the rounding.
    private Totals AddUp(int start, int count, Func<int, int, Totals> addBlock)
    {
        if (count <= BlockRows)
        {
            return addBlock(start, start + count);
        }

        var blocks = new Totals[CountBlocks(count)];
        ForBlocks(start, count, (from, to) => blocks[(from - start) / BlockRows] = addBlock(from, to));
        var all = blocks[0];
        foreach (var block in blocks.AsSpan(1))
        {
            var (sum, correction) = AddExactly(all.Sum, all.Correction, block.Sum);
            all = new Totals(sum, correction + block.Correction, all.Weight + block.Weight, all.Size + block.Size,
                all.IsConstant && block.IsConstant, all.Magnitude + block.Magnitude, Math.Max(all.Largest, block.Largest));
        }

        return all;
    }

    private Totals AddBlock(int from, int to, double first)
    {
        var constant = true;
        var (sum, correction, weight, size) = (0.0, 0.0, 0.0, 0.0);
        for (var i = from; i < to; i++)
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

            (sum, correction) = AddExactly(sum, correction, value);
        }

        return new Totals(sum, correction, weight, size, constant, 0, 0);
    }

    private Totals CenterBlock(int from, int to, double prediction)
    {
        var (sum, correction, magnitude, largest) = (0.0, 0.0, 0.0, 0.0);
        for (var i = from; i < to; i++)
        {
            var row = _rows[i];
            var distance = _targets[row] - prediction;
            largest = Math.Max(largest, Math.Abs(distance));
            if (_isWeighted)
            {
                _leafWeights[i] = _scaledWeights[row];
                distance *= _leafWeights[i];
            }

            if (_scaledSizes is not null)
            {
                _leafSizes[i] = _scaledSizes[row];
            }

            _centered[i] = distance;
            magnitude += Math.Abs(distance);
            (sum, correction) = AddExactly(sum, correction, distance);
        }

        return new Totals(sum, correction, 0, 0, false, magnitude, largest);
    }

    // Neumaier's sum keeps what each addition rounds away.
    private static (double Sum, double Correction) AddExactly(double sum, double correction, double value)
    {
        var next = sum + value;
        return (next, correction + (Math.Abs(sum) >= Math.Abs(value) ? (sum - next) + value : (value - next) + sum));
    }

    // The queue needs one order for all the leaves, so it cannot allow for the rounding error of each gain. Drop the last 16 bits of
    // a gain instead, so that the order of the columns, cuts and nodes decides most ties.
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

    // How much a split lowers the squared error, and a bound for the rounding error of that. The deviation is the distance of the
    // sum of one side from its share of the whole. Most splits lose to the best one without the bound, which is then 0.
    private static (double Gain, double Error) PlainGain(double deviation, double sumError, double left, double right, in Split best)
    {
        // A scaled weight can be too small to invert or to square the deviation first.
        var size = Math.Abs(deviation);
        var gain = size * ((size / left) + (size / right));
        return (gain, best.LosesTo(gain, 0) ? ((2 * size) + sumError) * ((sumError / left) + (sumError / right)) : 0);
    }

    // The same for the penalized error. The sums are those of the distances from the prediction. Shrinkage acts as extra rows at the
    // prediction. Without a split those rows would cost nothing.
    private (double Gain, double Error) PenalizedGain(double leftSum, double leftWeight, double rightSum, double rightWeight,
        double shrinkage, in Whole whole, in Split best)
    {
        var left = Move(leftSum, leftWeight, whole.Prediction, shrinkage);
        var right = Move(rightSum, rightWeight, whole.Prediction, shrinkage);
        var gain = left.Gain + right.Gain - whole.Paid;
        if (!best.LosesTo(gain, 0))
        {
            return (gain, 0);
        }

        // An error e in the sum of a side changes its gain by at most e (2 |step| + e / (weight + L2 + shrinkage)). The penalties
        // enter the same difference as the sum, so count their rounding with it.
        var penalties = 4 * Epsilon * (_l1 + (_l2 * Math.Abs(whole.Prediction)));
        var leftError = whole.SumError(leftWeight) + penalties;
        var rightError = whole.SumError(rightWeight) + penalties;
        return (gain, (leftError * ((2 * Math.Abs(left.Step)) + (leftError / (leftWeight + _l2 + shrinkage))))
            + (rightError * ((2 * Math.Abs(right.Step)) + (rightError / (rightWeight + _l2 + shrinkage))))
            + (4 * Epsilon * whole.Paid));
    }

    // The weight is the number of rows if every row counts once.
    private Split BestSplit(int column, int start, int count, Whole whole)
    {
        var data = _columns[column];
        var codes = data.Codes;
        Span<Bin> bins = stackalloc Bin[BinnedColumn.Missing + 1];
        bins.Clear();
        Span<double> binWeights = _isWeighted ? stackalloc double[BinnedColumn.Missing + 1] : [];
        Span<(double Weight, double Sum)> right = _isWeighted ? stackalloc (double, double)[data.Cuts.Length + 1] : [];
        if (_isWeighted)
        {
            binWeights.Clear();
            for (var i = start; i < start + count; i++)
            {
                var code = codes[_binRows[i]];
                ref var bin = ref bins[code];
                bin.Count++;
                bin.Sum += _centered[i];
                binWeights[code] += _leafWeights[i];
            }

            // Subtracting the left child from the parent can lose a much lighter right child.
            // Sum the nonmissing bins above each cut from the right so either side can be small.
            right[^1] = default;
            for (var i = data.Cuts.Length; i > 0; i--)
            {
                right[i - 1] = (right[i].Weight + binWeights[i], right[i].Sum + bins[i].Sum);
            }
        }
        else
        {
            for (var i = start; i < start + count; i++)
            {
                ref var bin = ref bins[codes[_binRows[i]]];
                bin.Count++;
                bin.Sum += _centered[i];
            }
        }

        Span<double> binSizes = _scaledSizes is null ? [] : stackalloc double[BinnedColumn.Missing + 1];
        Span<double> rightSizes = _scaledSizes is null ? [] : stackalloc double[data.Cuts.Length + 1];
        if (_scaledSizes is not null)
        {
            binSizes.Clear();
            for (var i = start; i < start + count; i++)
            {
                binSizes[codes[_binRows[i]]] += _leafSizes[i];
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
                if (_l1 == 0 && _l2 == 0)
                {
                    // Between-group sum of squares. Center before summing to preserve small
                    // differences between the means of two groups with a large common offset.
                    var (sum, side) = _isWeighted && other < n ? (otherSum, other) : (centeredSum, n);
                    var deviation = sum - (side * (whole.Residual / whole.Weight));
                    (gain, error) = PlainGain(deviation, whole.SumError(side), n, other, best);
                }
                else
                {
                    (gain, error) = PenalizedGain(centeredSum, n, _isWeighted ? otherSum : whole.Residual - centeredSum, other, 0,
                        whole, best);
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
    private Split BestCategorySplit(int column, int start, int count, Whole whole)
    {
        var codes = _columns[column].Codes;
        Span<Category> bins = stackalloc Category[BinnedColumn.Missing + 1];
        bins.Clear();
        if (_isWeighted)
        {
            for (var i = start; i < start + count; i++)
            {
                ref var bin = ref bins[codes[_binRows[i]]];
                bin.Count++;
                bin.Sum += _centered[i];
                bin.Magnitude += Math.Abs(_centered[i]);
                bin.Weight += _leafWeights[i];
            }
        }
        else
        {
            for (var i = start; i < start + count; i++)
            {
                ref var bin = ref bins[codes[_binRows[i]]];
                bin.Count++;
                bin.Sum += _centered[i];
                bin.Magnitude += Math.Abs(_centered[i]);
            }
        }

        if (_scaledSizes is not null)
        {
            for (var i = start; i < start + count; i++)
            {
                bins[codes[_binRows[i]]].Size += _leafSizes[i];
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

            // The rounding error of a sum is at most about the number of terms times the sum of their sizes. The targets of a
            // boosted tree are themselves rounded, so allow for some more operations.
            bin.MeanError = bin.Weight > 0 ? (bin.Count + 64) * Epsilon * (bin.Magnitude / bin.Weight) : 0;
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
                    var (sum, side) = right.Weight < left.Weight ? (right.Sum, right.Weight) : (left.Sum, left.Weight);
                    var deviation = sum - (side * (whole.Residual / whole.Weight));
                    (gain, error) = PlainGain(deviation, whole.SumError(side), left.Weight + _shrinkage, right.Weight + _shrinkage, best);
                }
                else
                {
                    (gain, error) = PenalizedGain(left.Sum, left.Weight, right.Sum, right.Weight, _shrinkage, whole, best);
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

    // The totals of a node before a split. The residual is the sum of the distances from the prediction, times their weights. The
    // magnitude is the sum of the sizes of those terms, and the largest is the longest distance.
    private readonly record struct Whole(double Weight, double Prediction, double Residual, double Paid, double RelativeError,
        double Magnitude, double Largest)
    {
        // Bounds the rounding error in the sum of one side. Each addition can be wrong by half an epsilon, so the error is at most
        // about half the number of rows times the sum of their sizes. The targets of a boosted tree are themselves rounded, so allow
        // for some more operations. The sum of the sizes is at most the magnitude, and at most the weight of the side times the
        // largest distance. The second limit keeps the gain from a very light side.
        internal double SumError(double weight) => RelativeError * Math.Min(Magnitude, weight * Largest);
    }

    // What the rows of a block or a node add up to. Each of the two passes over the rows fills in only the part that it needs.
    private readonly record struct Totals(double Sum, double Correction, double Weight, double Size, bool IsConstant,
        double Magnitude, double Largest);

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

    private readonly record struct Split(int Column, int Cut, int LeftCount, bool MissingLeft, double Gain, double Error,
        CategoryBins LeftBins = default)
    {
        // Different splits often have equal gains, above all with two labels or few distinct targets. Their sums can round
        // differently, and so can a weight and the same number of copies, or two processors. A later split therefore needs a lead that
        // rounding cannot explain, so that the order of the columns and cuts decides a tie. No split has a gain and an error of 0, so
        // the first split must beat that in the same way.
        internal bool LosesTo(double gain, double error) => gain - error > Gain + Error;
    }

    // The center is the prediction of the leaf before any shrinkage, in the units of the scaled targets.
    private readonly record struct Leaf(int Node, int Start, int Depth, double Center, Split Split);
}
