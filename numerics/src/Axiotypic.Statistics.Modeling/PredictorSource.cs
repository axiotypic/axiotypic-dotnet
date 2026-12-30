// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>The kind of fit that a <see cref="RegressionPredictor"/> came from.</summary>
public enum PredictorSource
{
    /// <summary>One set of coefficients, from a fit by least squares or maximum likelihood.</summary>
    Estimate,

    /// <summary>One set of coefficients for each draw of a Bayesian fit.</summary>
    Posterior,
}
