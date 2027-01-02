// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning.Trees;

// The settings that every boosted plan shares, apart from the number of trees.
internal sealed record BoostingSettings(IBoostingLoss Loss, RegressionTreeRegressor Tree, double LearningRate, double RowShare,
    double ColumnShare);

// The state of one fit. Every tree shares the bins, which come from all the training rows.
internal sealed class BoostingRun
{
    // Predicting rows outside the sample walks the tree for each row. Check between blocks of those walks, which workers share.
    private const int PredictionBlock = 4096;

    private readonly BoostingSettings _plan;
    private readonly IBoostingLoss _loss;
    private readonly BinnedColumn[] _columns;

    // The row of the bins for each training row, or null if a fit uses every row of the bins.
    private readonly int[]? _sourceRows;

    // For each column of categories with a bin for every code, the bins that the training rows have. They are null without
    // source rows, because the categories then come from the training rows.
    private readonly bool[]?[]? _foundBins;
    private readonly ParallelOptions _workers;
    private readonly TreeBuilder _builder;
    private readonly CancellationToken _cancellationToken;
    private readonly ulong _seed;
    private readonly int _width;
    private readonly double[] _targets;
    private readonly double[]? _weights;
    private readonly double[] _predictions;
    private readonly double[] _errors;
    private readonly double[] _curvatures;
    private readonly double[] _leafErrors;
    private readonly double[] _leafWeights;
    private readonly int[] _candidates;
    private readonly int _sampledRows;
    private readonly List<BoostedNode> _nodes = [];

    // The last bin that goes left at each node that splits on a number.
    private readonly List<byte> _cuts = [];
    private readonly List<double> _gains = [];
    private readonly List<int> _roots = [];
    private readonly List<CategoryBins> _sets = [];
    private readonly CategoryEncoder _encoder;

    // The inputs are checked apart from the categories, and the weights are all above 0. Without weights every row counts once.
    // The run keeps the targets and weights, so the caller must not change them.
    internal BoostingRun(BoostingSettings plan, in ReadOnlyTensorSpan<double> features, double[] targets, double[]? weights,
        FitOptions options, CancellationToken cancellationToken)
        : this(plan, CreateColumns(plan, features, weights, options, cancellationToken), null, targets, weights, options,
            cancellationToken)
    {
    }

    // Trains on some rows of a table, which are in increasing order, or on all of them. The targets and weights belong to the
    // training rows only.
    internal BoostingRun(BoostingSettings plan, BinnedTable table, int[]? sourceRows, double[] targets, double[]? weights,
        FitOptions options, CancellationToken cancellationToken)
        : this(plan, table.Columns, sourceRows, targets, weights, options, cancellationToken)
    {
    }

    private BoostingRun(BoostingSettings plan, BinnedColumn[] columns, int[]? sourceRows, double[] targets, double[]? weights,
        FitOptions options, CancellationToken cancellationToken)
    {
        _plan = plan;
        _cancellationToken = cancellationToken;
        _loss = plan.Loss;
        _seed = options.Seed!.Value;
        _width = columns.Length;
        _columns = columns;
        _sourceRows = sourceRows;
        _targets = targets;
        _weights = weights;
        _errors = new double[targets.Length];
        _curvatures = _loss.HasCurvature ? new double[targets.Length] : [];
        _leafErrors = _loss.UsesMedian ? new double[targets.Length] : [];
        _leafWeights = _loss.UsesMedian && _weights is not null ? new double[targets.Length] : [];
        _sampledRows = CountShare(plan.RowShare, targets.Length);
        _candidates = [.. Enumerable.Range(0, _width)];
        _workers = CreateWorkers(options, cancellationToken);
        _foundBins = sourceRows is null ? null : FindBins(columns, sourceRows, _workers);
        _encoder = _foundBins is null ? BinnedColumn.GetEncoder(columns, _width)
            : new CategoryEncoder(_width, [.. columns.Select((column, i) => _foundBins[i] is { } found
                ? column.Categories!.Restrict(found, targets.Length) : column.Categories).OfType<TrainingCategories>()]);
        _builder = new TreeBuilder(plan.Tree, columns, targets.Length, _weights, _workers,
            _loss.HasCurvature ? _curvatures : null, sourceRows);
        cancellationToken.ThrowIfCancellationRequested();
        Start = _loss.GetCenter(targets, weights);
        _predictions = new double[targets.Length];
        Array.Fill(_predictions, Start);
    }

    // The prediction before the first tree.
    internal double Start { get; }

    internal void AddTree()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        SampleRows();
        var candidates = SampleColumns();
        GetSteps();
        _cancellationToken.ThrowIfCancellationRequested();
        _builder.Fit(_errors, _sampledRows, candidates);
        var root = _nodes.Count;
        var firstSet = _sets.Count;
        _roots.Add(root);
        _sets.AddRange(_builder.CategorySets);
        for (var i = 0; i < _builder.Nodes.Length; i++)
        {
            var node = _builder.Nodes[i];
            _gains.Add(node.Gain);
            if (node.Left != 0)
            {
                _nodes.Add(new BoostedNode(node.Threshold, root + node.Left, node.Column, node.MissingLeft,
                    node.Set == 0 ? 0 : firstSet + node.Set));
                _cuts.Add(node.Cut);
                continue;
            }

            _cancellationToken.ThrowIfCancellationRequested();
            var rows = _builder.Rows.Slice(_builder.Starts[i], node.Rows);
            var value = _plan.LearningRate * (_loss.UsesMedian ? GetMedianError(rows) : node.Value);
            if (!double.IsFinite(value))
            {
                throw new OverflowException("The value of a leaf is outside the finite double range.");
            }

            _nodes.Add(new BoostedNode(value, 0, 0, false));
            _cuts.Add(0);
            var first = _builder.Starts[i];
            ForBlocks(node.Rows, (start, end) =>
            {
                foreach (var row in _builder.Rows[(first + start)..(first + end)])
                {
                    _predictions[row] += value;
                }
            });
        }

        ForBlocks(_targets.Length - _sampledRows, (start, end) =>
        {
            foreach (var row in _builder.Rows[(_sampledRows + start)..(_sampledRows + end)])
            {
                _predictions[row] += GetValue(root, _sourceRows is null ? row : _sourceRows[row]);
            }
        });
    }

    // Replaces the categories of other rows by their bins, and counts the rows with a new category. The features are dense, one row
    // after another, and checked.
    internal NewCategoryCounts Encode(double[] features)
    {
        var rows = features.Length / _width;
        var counts = _encoder.CountNew(features.AsReadOnlyTensorSpan([rows, _width]));
        for (var row = 0; row < rows && !_encoder.IsEmpty; row++)
        {
            _encoder.Encode(features.AsSpan(row * _width, _width));
        }

        return counts;
    }

    // Moves predictions for other rows by the last tree. The features come from Encode.
    internal void AddLastTree(ReadOnlySpan<double> features, Span<double> predictions)
    {
        var nodes = CollectionsMarshal.AsSpan(_nodes);
        var sets = CollectionsMarshal.AsSpan(_sets);
        for (var row = 0; row < predictions.Length; row++)
        {
            if (row % PredictionBlock == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
            }

            var values = features.Slice(row * _width, _width);
            predictions[row] += sets.IsEmpty ? BoostedNode.GetValue(nodes, _roots[^1], values)
                : BoostedNode.GetValue(nodes, sets, _roots[^1], values);
        }
    }

    // Moves predictions for other rows of the table by the last tree.
    internal void AddLastTree(int[] tableRows, double[] predictions)
    {
        var root = _roots[^1];
        ForBlocks(tableRows.Length, (start, end) =>
        {
            for (var i = start; i < end; i++)
            {
                predictions[i] += GetValue(root, tableRows[i]);
            }
        });
    }

    // Predicts other rows of the table with the first trees. The bins lead to the same leaves as the values, and the trees add up
    // in the same order, so a model of these trees gives the same bits.
    internal double[] Predict(int trees, int[] tableRows)
    {
        var predictions = new double[tableRows.Length];
        ForBlocks(tableRows.Length, (start, end) =>
        {
            predictions.AsSpan(start..end).Fill(Start);
            for (var tree = 0; tree < trees; tree++)
            {
                for (var i = start; i < end; i++)
                {
                    predictions[i] += GetValue(_roots[tree], tableRows[i]);
                }
            }
        });
        return predictions;
    }

    // Counts the other rows of the table that have a category which no training row has.
    internal NewCategoryCounts CountNewCategories(int[] tableRows)
    {
        var byColumn = new int[_width];
        var isNew = new bool[tableRows.Length];
        for (var column = 0; column < _width; column++)
        {
            if (_foundBins?[column] is not { } found)
            {
                continue;
            }

            _cancellationToken.ThrowIfCancellationRequested();
            var codes = _columns[column].Codes;
            for (var i = 0; i < tableRows.Length; i++)
            {
                var code = codes[tableRows[i]];
                if (code != BinnedColumn.Missing && !found[code])
                {
                    byColumn[column]++;
                    isNew[i] = true;
                }
            }
        }

        return new NewCategoryCounts(isNew.AsSpan().Count(true), byColumn);
    }

    // Keeps the first trees only.
    internal BoostedEnsemble GetEnsemble(int trees)
    {
        var count = trees == _roots.Count ? _nodes.Count : _roots[trees];
        var gains = new double[_width];
        var sets = new List<CategoryBins>();
        for (var i = 0; i < count; i++)
        {
            var node = _nodes[i];
            if (node.Left != 0)
            {
                gains[node.Column] += _gains[i];
            }

            CollectionsMarshal.SetCount(sets, Math.Max(sets.Count, node.Set));
            if (node.Set != 0)
            {
                var set = _sets[node.Set - 1];
                sets[node.Set - 1] = _foundBins?[node.Column] is { } found ? set.Renumber(found) : set;
            }
        }

        return new BoostedEnsemble(Start, [.. _roots[..trees]], [.. _nodes[..count]], gains, [.. sets], _encoder);
    }

    private static ParallelOptions CreateWorkers(FitOptions options, CancellationToken cancellationToken) => new()
    {
        MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
        CancellationToken = cancellationToken,
    };

    private static BinnedColumn[] CreateColumns(BoostingSettings plan, in ReadOnlyTensorSpan<double> features, double[]? weights,
        FitOptions options, CancellationToken cancellationToken)
    {
        plan.Tree.Categories?.Check(features);
        return BinnedColumn.Create(features, plan.Tree.Categories, weights, CreateWorkers(options, cancellationToken));
    }

    // With more codes than bins, some codes share the bin for missing values, and the bins cannot tell which of them occur. Such a
    // column keeps the categories of the whole table.
    private static bool[]?[] FindBins(BinnedColumn[] columns, int[] rows, ParallelOptions workers)
    {
        var found = new bool[]?[columns.Length];
        Parallel.For(0, columns.Length, workers, i =>
        {
            if (columns[i].Categories is { PooledCodes.Count: 0 })
            {
                found[i] = columns[i].FindBins(rows);
            }
        });
        return found;
    }

    private void GetSteps()
    {
        var overflowed = 0;
        ForBlocks(_targets.Length, (start, end) =>
        {
            var curvatures = _loss.HasCurvature ? _curvatures.AsSpan(start..end) : [];
            if (!_loss.TryGetSteps(_targets.AsSpan(start..end), _predictions.AsSpan(start..end), _errors.AsSpan(start..end),
                curvatures))
            {
                Interlocked.Exchange(ref overflowed, 1);
            }
        });
        if (overflowed != 0)
        {
            throw new OverflowException("The targets are so far apart that an error is outside the finite double range.");
        }
    }

    // Each row has its own result, so the number of workers cannot change any.
    private void ForBlocks(int rows, Action<int, int> work)
    {
        var blocks = (int)(((long)rows + PredictionBlock - 1) / PredictionBlock);
        if (blocks > 1 && _workers.MaxDegreeOfParallelism != 1)
        {
            Parallel.For(0, blocks, _workers, Run);
            return;
        }

        for (var block = 0; block < blocks; block++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            Run(block);
        }

        void Run(int block) => work(block * PredictionBlock, (int)Math.Min(rows, (block + 1L) * PredictionBlock));
    }

    // At least one row or column, to the nearest.
    private static int CountShare(double share, int count) => Math.Max(1, FoldAssignment.RoundShare(share, count));

    // Lists the sampled rows and then the others, both in increasing order.
    private void SampleRows()
    {
        var rows = _builder.Rows;
        if (_sampledRows == rows.Length)
        {
            for (var row = 0; row < rows.Length; row++)
            {
                rows[row] = row;
            }

            return;
        }

        Sample(rows, _sampledRows, RandomStreamOperation.LearningBoostingRows);
    }

    private int[] SampleColumns()
    {
        var count = CountShare(_plan.ColumnShare, _width);
        if (count == _width)
        {
            return _candidates;
        }

        Sample(_candidates, count, RandomStreamOperation.LearningBoostingColumns);
        return _candidates[..count];
    }

    // Selection sampling, algorithm S in section 3.4.2 of Knuth's The Art of Computer Programming. Each item is selected with
    // a chance that depends on how many are still needed, so every sample of this size is equally likely. The number of
    // the tree selects the stream. The order of the draws is part of what a seed means and must not change.
    private void Sample(Span<int> items, int count, RandomStreamOperation use)
    {
        var random = PhiloxStreams.Create(_seed, use, job: _roots.Count);
        var (selected, other) = (0, count);
        for (var item = 0; item < items.Length; item++)
        {
            if (random.NextDouble() * (items.Length - item) < count - selected)
            {
                items[selected++] = item;
            }
            else
            {
                items[other++] = item;
            }
        }
    }

    private double GetMedianError(ReadOnlySpan<int> rows)
    {
        for (var i = 0; i < rows.Length; i++)
        {
            _leafErrors[i] = _targets[rows[i]] - _predictions[rows[i]];
            if (_weights is not null)
            {
                _leafWeights[i] = _weights[rows[i]];
            }
        }

        return _loss.GetCenter(_leafErrors.AsSpan(0, rows.Length), _weights is null ? [] : _leafWeights.AsSpan(0, rows.Length));
    }

    // Follows the bins of one row through a tree to what its leaf adds.
    private double GetValue(int root, int binRow)
    {
        var nodes = CollectionsMarshal.AsSpan(_nodes);
        var index = root;
        while (nodes[index].Left != 0)
        {
            ref readonly var node = ref nodes[index];
            var code = _columns[node.Column].Codes[binRow];
            var left = node.Set != 0 ? _sets[node.Set - 1].Contains(code)
                : code == BinnedColumn.Missing ? node.MissingLeft : code <= _cuts[index];
            index = left ? node.Left : node.Left + 1;
        }

        return nodes[index].Number;
    }
}
