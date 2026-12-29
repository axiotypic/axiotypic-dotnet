// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Groups each feature into at most 255 bins and learns where to send missing values at each split.</summary>
/// <remarks>Training borrows the inputs. Prediction uses only the thresholds and leaf values in the fitted model.
/// Training and prediction accept NaN for a missing feature and reject infinity. Targets must be finite. In a column of
/// <see cref="Categories"/>, any value other than NaN must be a whole number from 0 to <see cref="int.MaxValue"/>.</remarks>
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

    /// <summary>Maximum number of leaves.</summary>
    public int MaxLeaves { get; }

    /// <summary>Maximum number of splits on a path.</summary>
    public int MaxDepth { get; }

    /// <summary>Minimum observations on either side of a split.</summary>
    public int MinRowsPerLeaf { get; }

    /// <summary>Minimum improvement a split must exceed.</summary>
    public double MinGain { get; }

    /// <summary>Amount subtracted from the magnitude of a leaf's target sum, down to zero.</summary>
    public double L1Penalty { get; }

    /// <summary>Amount added to a leaf's row count when dividing its adjusted target sum.</summary>
    public double L2Penalty { get; }

    /// <summary>The columns that hold categories and the limits for rare ones, or null if every column holds numbers.</summary>
    public CategoryColumns? Categories { get; }

    /// <inheritdoc/>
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
