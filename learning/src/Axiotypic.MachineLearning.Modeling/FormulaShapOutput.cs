// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>The scale on which to average predictions and measure contributions.</summary>
public enum FormulaShapOutput
{
    /// <summary>The Gaussian response mean.</summary>
    Mean,
    /// <summary>The binomial probability of success in one trial.</summary>
    Probability,
    /// <summary>The expected number of successes in the query's trials.</summary>
    ExpectedSuccesses,
    /// <summary>The Poisson mean per unit of exposure for a fit with log exposure.</summary>
    Rate,
    /// <summary>The expected Poisson count at the query's offset or exposure, if any.</summary>
    ExpectedCount,
    /// <summary>The Gaussian mean, binomial log odds or log expected count, including any offset.</summary>
    LinearPredictor,
}
