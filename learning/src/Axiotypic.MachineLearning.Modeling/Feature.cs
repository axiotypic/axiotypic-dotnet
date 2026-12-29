// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Describes how to turn one named predictor into one or more numeric columns.</summary>
/// <remarks>Use <see cref="Features.Combine"/> to apply several branches to the same rows.
/// A branch specifies a rule. Fitting the plan learns the values that rule needs from the training rows.</remarks>
public abstract class Feature
{
    internal Feature(ColumnRef source) => Source = source;

    /// <summary>Gets the required name and element type of the original predictor.</summary>
    public ColumnRef Source { get; }

    internal abstract FittedFeature Fit(FrameColumnIndex train, DesignMatrixBuilder builder, int[]? sourceRows);
}
