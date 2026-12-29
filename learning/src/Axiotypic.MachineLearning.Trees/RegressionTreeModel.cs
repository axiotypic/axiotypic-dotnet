// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Predicts by following numeric cuts and a separate direction for missing values at each node.</summary>
public sealed class RegressionTreeModel : RegressionModel
{
    private readonly TreeNode[] _nodes;

    internal RegressionTreeModel(int featureCount, TreeNode[] nodes) : base(featureCount) => _nodes = nodes;

    /// <summary>Number of terminal nodes. A constant predictor has one.</summary>
    public int LeafCount => (_nodes.Length / 2) + 1;

    /// <inheritdoc/>
    public override bool AcceptsMissingFeatures => true;

    internal ReadOnlySpan<TreeNode> Nodes => _nodes;

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        for (var row = 0; row < destination.Length; row++)
        {
            ref readonly var node = ref _nodes[0];
            while (node.Left != 0)
            {
                var value = features[row, node.Column];
                var left = double.IsNaN(value) ? node.MissingLeft : value <= node.Threshold;
                node = ref _nodes[left ? node.Left : node.Left + 1];
            }

            destination[row] = node.Value;
        }
    }
}

// Children are consecutive. Index zero belongs to the root, so it cannot be a child. The cut is the last bin that goes left.
internal readonly record struct TreeNode(int Rows, double Value, int Left = 0, int Column = 0,
    double Threshold = 0, bool MissingLeft = false, byte Cut = 0, double Gain = 0);
