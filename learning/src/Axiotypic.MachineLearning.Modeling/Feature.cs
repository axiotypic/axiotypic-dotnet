// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>One branch of a feature plan. Every branch reads the same input rows.</summary>
public abstract class Feature
{
    internal Feature(ColumnRef source) => Source = source;

    /// <summary>Gets the required name and element type.</summary>
    public ColumnRef Source { get; }

    internal abstract FittedFeature Fit(FrameColumnIndex train, DesignMatrixBuilder builder, int[]? sourceRows);
}
