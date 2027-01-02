// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning.Trees;

// A starting value and a sequence of trees. Each tree adds the value of the leaf that a row reaches.
internal sealed class BoostedEnsemble
{
    private readonly int[] _roots;
    private readonly BoostedNode[] _nodes;
    private readonly double[] _gains;
    private readonly int[] _splitCounts;
    private readonly CategoryBins[] _sets;
    private readonly CategoryEncoder? _encoder;
    private readonly TrainingCategories[] _usedCategories;

    // Takes over the arrays, so the caller must not change them later. Without categories there are no sets and no encoder.
    internal BoostedEnsemble(double start, int[] roots, BoostedNode[] nodes, double[] gains, CategoryBins[]? sets = null,
        CategoryEncoder? encoder = null)
    {
        _sets = sets ?? [];
        _encoder = encoder is { IsEmpty: false } ? encoder : null;
        Start = start;
        _roots = roots;
        _nodes = nodes;
        _gains = gains;
        _splitCounts = new int[gains.Length];
        foreach (var node in nodes)
        {
            if (node.Left != 0)
            {
                _splitCounts[node.Column]++;
            }
        }

        _usedCategories = _encoder?.UsedBy(_splitCounts) ?? [];
    }

    internal double Start { get; }

    internal int FeatureCount => _gains.Length;

    internal ReadOnlySpan<int> Roots => _roots;

    internal ReadOnlySpan<BoostedNode> Nodes => _nodes;

    internal ReadOnlySpan<double> TotalGains => _gains;

    internal ReadOnlySpan<int> SplitCounts => _splitCounts;

    internal IReadOnlyList<TrainingCategories> Categories => _encoder?.Categories ?? [];

    // Each split on categories has the position of its set here, plus 1.
    internal ReadOnlySpan<CategoryBins> CategorySets => _sets;

    // Cuts and leaf values come from the training rows.
    internal SavedTrainingData TrainingData => _nodes.Length > 0 ? SavedTrainingData.Derived : SavedTrainingData.None;

    internal NewCategoryCounts CountNewCategories(Tensor<double> features) =>
        (_encoder ?? new CategoryEncoder(FeatureCount, [])).CountNew(features);

    internal void Predict(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        // Check every row before writing a prediction.
        _encoder?.Check(features);

        // With only categories, fill the slots used by the trees directly from a contiguous matrix.
        var categories = _encoder?.Categories.Count == FeatureCount && DenseData.TryGetValues(features, out var all)
            ? all : default;

        var scratch = ArrayPool<double>.Shared.Rent(FeatureCount);
        try
        {
            for (var row = 0; row < destination.Length; row++)
            {
                if (_usedCategories.Length != 0)
                {
                    destination[row] = PredictWithCategories(features, categories, row, scratch.AsSpan(0, FeatureCount));
                    continue;
                }

                var values = DenseData.ReadRow(features, row, scratch.AsSpan(0, FeatureCount));

                // Training adds the trees in the same order, so it gives the same bits.
                var prediction = Start;
                foreach (var root in _roots)
                {
                    prediction += BoostedNode.GetValue(_nodes, root, values);
                }

                destination[row] = prediction;
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(scratch);
        }
    }

    private double PredictWithCategories(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> categories,
        int row, Span<double> values)
    {
        if (categories.IsEmpty)
        {
            DenseData.CopyRow(features, row, values);
            CategoryEncoder.Encode(values, values, _usedCategories);
        }
        else
        {
            CategoryEncoder.Encode(categories.Slice(row * FeatureCount, FeatureCount), values, _usedCategories);
        }

        var prediction = Start;
        foreach (var root in _roots)
        {
            prediction += BoostedNode.GetValue(_nodes, _sets, root, values);
        }

        return prediction;
    }
}

// One node of any tree. Left is the position of the first of two consecutive children among all the nodes, or 0 for a leaf.
// The number is the largest value that goes left, or what a leaf adds to a prediction. A split on categories has the number 0 and
// a set, which is a position among the sets of all the trees, plus 1. Any other node has the set 0.
internal readonly record struct BoostedNode(double Number, int Left, int Column, bool MissingLeft, int Set = 0)
{
    // Takes a row from an encoder, which holds bins in place of categories.
    internal static double GetValue(ReadOnlySpan<BoostedNode> nodes, ReadOnlySpan<CategoryBins> sets, int root,
        ReadOnlySpan<double> row)
    {
        ref readonly var node = ref nodes[root];
        while (node.Left != 0)
        {
            var value = row[node.Column];
            var left = node.Set == 0 ? (double.IsNaN(value) ? node.MissingLeft : value <= node.Number)
                : sets[node.Set - 1].Contains((int)value);
            node = ref nodes[left ? node.Left : node.Left + 1];
        }

        return node.Number;
    }

    // For trees without a split on categories.
    internal static double GetValue(ReadOnlySpan<BoostedNode> nodes, int root, ReadOnlySpan<double> row)
    {
        ref readonly var node = ref nodes[root];
        while (node.Left != 0)
        {
            var value = row[node.Column];
            var left = double.IsNaN(value) ? node.MissingLeft : value <= node.Number;
            node = ref nodes[left ? node.Left : node.Left + 1];
        }

        return node.Number;
    }
}
