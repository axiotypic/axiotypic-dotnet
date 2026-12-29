// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Predicts by following a cut or a set of categories at each node, and a separate direction for missing values.</summary>
public sealed class RegressionTreeModel : RegressionModel
{
    private readonly TreeNode[] _nodes;
    private readonly CategoryBins[] _sets;
    private readonly CategoryEncoder _encoder;

    // Without categories.
    internal RegressionTreeModel(int featureCount, TreeNode[] nodes) : this(nodes, [], new CategoryEncoder(featureCount, []))
    {
    }

    // Takes over the arrays, so the caller must not change them later.
    internal RegressionTreeModel(TreeNode[] nodes, CategoryBins[] sets, CategoryEncoder encoder) : base(encoder.Width)
    {
        _nodes = nodes;
        _sets = sets;
        _encoder = encoder;
    }

    /// <summary>Number of terminal nodes. A constant predictor has one.</summary>
    public int LeafCount => (_nodes.Length / 2) + 1;

    /// <inheritdoc/>
    public override bool AcceptsMissingFeatures => true;

    /// <summary>Gets the categories that the training rows had, for each column marked as a category, in column order.</summary>
    public IReadOnlyList<TrainingCategories> Categories => _encoder.Categories;

    internal ReadOnlySpan<TreeNode> Nodes => _nodes;

    // Each split on categories has the position of its set here, plus 1.
    internal ReadOnlySpan<CategoryBins> CategorySets => _sets;

    /// <summary>Counts the rows with a category that the training rows did not have. Predictions treat it as missing.</summary>
    /// <exception cref="ArgumentException">The matrix has the wrong shape, or a value is infinite or not a valid
    /// category.</exception>
    public NewCategoryCounts CountNewCategories(Tensor<double> features) => _encoder.CountNew(features);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">A value in a column of categories is not a whole number from 0 to
    /// <see cref="int.MaxValue"/>, or NaN.</exception>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if (!_encoder.IsEmpty)
        {
            PredictWithCategories(features, destination);
            return;
        }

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

    private void PredictWithCategories(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        // Check every row before writing a prediction.
        _encoder.Check(features);
        var values = new double[FeatureCount];
        for (var row = 0; row < destination.Length; row++)
        {
            DenseData.CopyRow(features, row, values);
            _encoder.Encode(values);
            ref readonly var node = ref _nodes[0];
            while (node.Left != 0)
            {
                var value = values[node.Column];
                var left = double.IsNaN(value) ? node.MissingLeft
                    : node.Set == 0 ? value <= node.Threshold : _sets[node.Set - 1].Contains((int)value);
                node = ref _nodes[left ? node.Left : node.Left + 1];
            }

            destination[row] = node.Value;
        }
    }
}

// Children are consecutive. Index zero belongs to the root, so it cannot be a child. The cut is the last bin that goes left.
// A split on categories has no threshold or cut. Its set is a position among those of the tree, plus 1.
internal readonly record struct TreeNode(int Rows, double Value, int Left = 0, int Column = 0,
    double Threshold = 0, bool MissingLeft = false, byte Cut = 0, double Gain = 0, int Set = 0);
