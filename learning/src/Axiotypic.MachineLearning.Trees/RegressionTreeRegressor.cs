// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>A plan for fitting a single regression tree to a matrix of features and one finite target per row.</summary>
/// <remarks>
/// Use <see cref="TreeRegressors.RegressionTree"/> to create the plan. Fitting groups values in each
/// column into at most 254 bins plus a bin for missing values. These groups limit the cuts the tree
/// needs to try. The model keeps the chosen splits and leaf predictions without retaining the input matrix.
/// <para>Supply NaN for a missing feature. A nonmissing value in a marked column must be a whole number
/// from zero to <see cref="int.MaxValue"/>. To fit with row weights, use boosted trees.</para>
/// </remarks>
public sealed class RegressionTreeRegressor : Regressor<RegressionTreeModel>
{
    internal RegressionTreeRegressor(int maxLeaves, int maxDepth, int minRowsPerLeaf, double minGain,
        double l1Penalty, double l2Penalty, CategoryColumns? categories)
    {
        MaxLeaves = maxLeaves;
        MaxDepth = maxDepth;
        MinRowsPerLeaf = minRowsPerLeaf;
        MinGain = minGain;
        L1Penalty = l1Penalty;
        L2Penalty = l2Penalty;
        Categories = categories;
    }

    /// <summary>Gets the maximum number of leaves. The tree may stop sooner if no split qualifies.</summary>
    public int MaxLeaves { get; }

    /// <summary>Gets the maximum number of splits along a path. The root has depth zero.</summary>
    public int MaxDepth { get; }

    /// <summary>Gets the minimum row count on each side of a split, or the minimum total row weight in weighted boosting.</summary>
    public int MinRowsPerLeaf { get; }

    /// <summary>Gets the gain a split must strictly exceed. A gain equal to this limit is insufficient, and so is one that
    /// exceeds it by no more than rounding could explain.</summary>
    public double MinGain { get; }

    /// <summary>Gets the amount subtracted from the magnitude of a leaf's target sum, down to zero.</summary>
    /// <remarks>For targets 2 and 4 with this penalty set to 1, the adjusted sum is 5.
    /// With no other penalties, the leaf predicts 5 / 2 = 2.5.</remarks>
    public double L1Penalty { get; }

    /// <summary>Gets the amount added to the denominator when calculating a leaf value.</summary>
    /// <remarks>In ordinary regression a leaf with target sum 6, two rows and this penalty set to 1
    /// predicts 6 / (2 + 1) = 2 if <see cref="L1Penalty"/> is zero.</remarks>
    public double L2Penalty { get; }

    /// <summary>Gets the category settings supplied to the plan, or null if none were supplied.</summary>
    public CategoryColumns? Categories { get; }

    /// <summary>Gets whether a feature may be missing. NaN follows the learned direction at each split.
    /// Infinity is invalid.</summary>
    public override bool AcceptsMissingFeatures => true;

    /// <inheritdoc/>
    protected override RegressionTreeModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var workers = new ParallelOptions
        {
            MaxDegreeOfParallelism = options.MaxDegreeOfParallelism,
            CancellationToken = cancellationToken,
        };
        // Without room for a split there is no need for bins.
        var width = (int)features.Lengths[1];
        var canSplit = MaxLeaves > 1 && MaxDepth > 0 && targets.Length / 2 >= MinRowsPerLeaf;
        Categories?.Check(features);
        // The model reports its categories, even if it has no split.
        var columns = canSplit || Categories is not null ? BinnedColumn.Create(features, Categories, [], workers) : [];
        var builder = new TreeBuilder(this, columns, targets.Length, null, workers);
        for (var row = 0; row < targets.Length; row++)
        {
            builder.Rows[row] = row;
        }

        builder.Fit(targets, targets.Length, canSplit ? [.. Enumerable.Range(0, width)] : []);
        return new RegressionTreeModel(builder.Nodes.ToArray(), builder.CategorySets.ToArray(),
            BinnedColumn.GetEncoder(columns, width));
    }
}
