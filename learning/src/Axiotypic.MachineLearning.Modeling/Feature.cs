// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Describes how to turn one named predictor into one or more numeric columns.</summary>
/// <remarks>
/// Each rule in a <see cref="FeaturePlan"/> is called a branch. For example, a branch for a duration
/// can fill missing values and produce one column. A branch for a site with three possible names
/// produces two columns that indicate which site a row belongs to. Use <see cref="Features.Combine"/>
/// to choose the branches and their order. The plan learns values such as the mean duration when you fit it.
/// </remarks>
public abstract class Feature
{
    internal Feature(ColumnRef source) => Source = source;

    /// <summary>Gets the required name and element type of the original predictor.</summary>
    public ColumnRef Source { get; }

    internal abstract FittedFeature Fit(FrameColumnIndex train, DesignMatrixBuilder builder, int[]? sourceRows);
}
