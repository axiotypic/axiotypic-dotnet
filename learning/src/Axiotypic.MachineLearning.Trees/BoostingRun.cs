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
    // Predicting rows outside the sample walks the tree for each row. Check between blocks of those walks.
    private const int PredictionBlock = 4096;

    private readonly BoostingSettings _plan;
    private readonly IBoostingLoss _loss;
    private readonly BinnedColumn[] _columns;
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
    private readonly List<double> _gains = [];
    private readonly List<int> _roots = [];
    private readonly List<CategoryBins> _sets = [];
    private readonly CategoryEncoder _encoder;

    // The inputs are checked apart from the categories, and the weights are all above 0. Without weights every row counts once.
    internal BoostingRun(BoostingSettings plan, in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        _plan = plan;
        _cancellationToken = cancellationToken;
        _loss = plan.Loss;
        _seed = options.Seed!.Value;
        _width = (int)features.Lengths[1];
        _targets = targets.ToArray();
        _weights = weights.IsEmpty ? null : weights.ToArray();
        _errors = new double[targets.Length];
        _curvatures = _loss.HasCurvature ? new double[targets.Length] : [];
        _leafErrors = _loss.UsesMedian ? new double[targets.Length] : [];
        _leafWeights = _loss.UsesMedian && _weights is not null ? new double[targets.Length] : [];
        _sampledRows = CountShare(plan.RowShare, targets.Length);
        _candidates = [.. Enumerable.Range(0, _width)];
        var workers = new ParallelOptions
        {
            MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
            CancellationToken = cancellationToken,
        };
        plan.Tree.Categories?.Check(features);
        _columns = BinnedColumn.Create(features, plan.Tree.Categories, weights, workers);
        _encoder = BinnedColumn.GetEncoder(_columns, _width);
        _builder = new TreeBuilder(plan.Tree, _columns, targets.Length, _weights, workers,
            _loss.HasCurvature ? _curvatures : null);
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
        _loss.GetSteps(_targets, _predictions, _errors, _curvatures);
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
            foreach (var row in rows)
            {
                _predictions[row] += value;
            }
        }

        var remaining = _builder.Rows[_sampledRows..];
        for (var i = 0; i < remaining.Length; i++)
        {
            if (i % PredictionBlock == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
            }

            var row = remaining[i];
            _predictions[row] += _nodes[root + FindLeaf(row)].Number;
        }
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

    // Keeps the first trees only.
    internal BoostedEnsemble GetEnsemble(int trees)
    {
        var count = trees == _roots.Count ? _nodes.Count : _roots[trees];
        var gains = new double[_width];
        var sets = 0;
        for (var i = 0; i < count; i++)
        {
            if (_nodes[i].Left != 0)
            {
                gains[_nodes[i].Column] += _gains[i];
                sets = Math.Max(sets, _nodes[i].Set);
            }
        }

        return new BoostedEnsemble(Start, [.. _roots[..trees]], [.. _nodes[..count]], gains, [.. _sets[..sets]], _encoder);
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

    // Follows the bins of a training row through the last tree of the builder.
    private int FindLeaf(int row)
    {
        var index = 0;
        while (_builder.Nodes[index] is { Left: not 0 } node)
        {
            var code = _columns[node.Column].Codes[row];
            var left = node.Set == 0 ? (code == BinnedColumn.Missing ? node.MissingLeft : code <= node.Cut)
                : _builder.CategorySets[node.Set - 1].Contains(code);
            index = left ? node.Left : node.Left + 1;
        }

        return index;
    }
}
