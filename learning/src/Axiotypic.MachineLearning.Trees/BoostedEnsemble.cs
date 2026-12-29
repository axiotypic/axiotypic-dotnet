// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

// A starting value and a sequence of trees. Each tree adds the value of the leaf that a row reaches.
internal sealed class BoostedEnsemble
{
    private readonly int[] _roots;
    private readonly BoostedNode[] _nodes;
    private readonly double[] _gains;
    private readonly int[] _splitCounts;

    // Takes over the arrays, so the caller must not change them later.
    internal BoostedEnsemble(double start, int[] roots, BoostedNode[] nodes, double[] gains)
    {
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
    }

    internal double Start { get; }

    internal int FeatureCount => _gains.Length;

    internal ReadOnlySpan<int> Roots => _roots;

    internal ReadOnlySpan<BoostedNode> Nodes => _nodes;

    internal ReadOnlySpan<double> TotalGains => _gains;

    internal ReadOnlySpan<int> SplitCounts => _splitCounts;

    internal void Predict(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        // Only a matrix with a stride between columns needs a copy of each row.
        var scratch = ArrayPool<double>.Shared.Rent(FeatureCount);
        try
        {
            for (var row = 0; row < destination.Length; row++)
            {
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
}

// One node of any tree. Left is the position of the first of two consecutive children among all the nodes, or 0 for a leaf.
// The number is the largest value that goes left, or what a leaf adds to a prediction.
internal readonly record struct BoostedNode(double Number, int Left, int Column, bool MissingLeft)
{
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
