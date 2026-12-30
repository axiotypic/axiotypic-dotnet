// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Holds the rules learned for one predictor by <see cref="FeaturePlan.Fit"/>.</summary>
/// <remarks>Inspect <see cref="FittedNumericFeature"/> for the replacement value and scaling rule,
/// or <see cref="FittedTreatmentFeature"/> for the category keys. To prepare all predictors in
/// the fitted order, call <see cref="FittedFeaturePlan.Transform"/>.</remarks>
public abstract class FittedFeature
{
    internal FittedFeature(ColumnRef source) => Source = source;

    /// <summary>Gets the name and element type to supply for this predictor in new frames.</summary>
    public ColumnRef Source { get; }

    // The schema consumes numeric values and zero-based level positions, one array per predictor.
    internal abstract double[] Prepare(FrameColumnIndex data, int[]? sourceRows, ReadOnlySpan<double> destination);
}
