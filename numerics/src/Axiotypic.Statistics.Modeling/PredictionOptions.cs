// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>The choices for <see cref="RegressionPredictor.PredictIntervals"/> that have a default.</summary>
public sealed class PredictionOptions
{
    /// <summary>Gets the scale of the means and limits, or null for <see cref="RegressionPredictor.DefaultScale"/>.</summary>
    public PredictionScale? Scale { get; init; }
}
