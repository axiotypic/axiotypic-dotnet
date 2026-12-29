// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>The scale of a prediction from a regression model.</summary>
/// <remarks>Each response family supports some of these scales. A method that takes one says which.</remarks>
public enum PredictionScale
{
    /// <summary>The mean of a Gaussian response.</summary>
    Mean,
    /// <summary>The binomial probability of success in one trial.</summary>
    Probability,
    /// <summary>The expected number of successes in the trials of the row.</summary>
    ExpectedSuccesses,
    /// <summary>The Poisson mean per unit of exposure, for a model with log exposure.</summary>
    Rate,
    /// <summary>The expected Poisson count at the offset or exposure of the row, if any.</summary>
    ExpectedCount,
    /// <summary>The Gaussian mean, the binomial log odds or the log of the expected count, including any offset.</summary>
    LinearPredictor,
}
