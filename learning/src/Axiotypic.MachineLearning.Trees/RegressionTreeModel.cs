// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Predicts a number by following one path from the root of a fitted tree to a leaf.</summary>
/// <remarks>A numeric value goes left when it is at most the cut. A category goes left if it belongs
/// to the set stored at that split. Missing values follow the direction chosen during fitting.
/// Supply the features in the same order and units used for training.</remarks>
public sealed class RegressionTreeModel : RegressionModel
{
    private readonly TreeNode[] _nodes;
    private readonly CategoryBins[] _sets;
    private readonly CategoryEncoder _encoder;
    private readonly TrainingCategories[] _splitColumns;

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
        // Index by the split's set so a prediction only looks up codes along the path it follows.
        _splitColumns = sets.Length == 0 ? [] : new TrainingCategories[sets.Length];
        if (sets.Length > 0)
        {
            foreach (var node in nodes)
            {
                if (node.Set > 0)
                {
                    _splitColumns[node.Set - 1] = encoder.ColumnAt(node.Column);
                }
            }
        }
    }

    /// <summary>Gets the number of terminal nodes. One leaf gives every row the same prediction.</summary>
    public int LeafCount => (_nodes.Length / 2) + 1;

    /// <summary>Gets whether a feature may be missing. NaN follows the learned direction at each split.
    /// Infinity is invalid.</summary>
    public override bool AcceptsMissingFeatures => true;

    /// <summary>Gets the training codes for each marked column in increasing column order.
    /// The list is empty when every column is numeric.</summary>
    public IReadOnlyList<TrainingCategories> Categories => _encoder.Categories;

    internal ReadOnlySpan<TreeNode> Nodes => _nodes;

    // Each split on categories has the position of its set here, plus 1.
    internal ReadOnlySpan<CategoryBins> CategorySets => _sets;

    /// <summary>Counts rows containing category codes that the model never saw during training.</summary>
    /// <param name="features">A matrix with the training columns in their original order and the same category codes.</param>
    /// <returns>Counts by column and the number of distinct rows affected. Missing values and known codes
    /// pooled with missing values do not count as new.</returns>
    /// <remarks>New codes follow the missing branch during prediction. This check leaves the model unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is null.</exception>
    /// <exception cref="ArgumentException">The matrix has the wrong shape, a feature is infinite or a marked
    /// column contains a value other than NaN or an integer from zero to <see cref="int.MaxValue"/>.</exception>
    public NewCategoryCounts CountNewCategories(Tensor<double> features) => _encoder.CountNew(features);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">A marked column contains a value other than NaN or an integer
    /// from zero to <see cref="int.MaxValue"/>.</exception>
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
        for (var row = 0; row < destination.Length; row++)
        {
            ref readonly var node = ref _nodes[0];
            while (node.Left != 0)
            {
                var value = features[row, node.Column];
                if (node.Set > 0)
                {
                    value = _splitColumns[node.Set - 1].Encode(value);
                }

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
