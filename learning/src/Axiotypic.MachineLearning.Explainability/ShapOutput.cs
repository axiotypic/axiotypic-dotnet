// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>The scale on which predictions are averaged and contributions add up.</summary>
/// <remarks>
/// For binary classification, the base value is the mean of the scores on the chosen scale.
/// Averaging log odds can give a different result from taking the log odds of the mean probability.
/// </remarks>
public enum ShapOutput
{
    /// <summary>The regressor's prediction.</summary>
    Prediction,

    /// <summary>The probability of the positive label, from zero to one.</summary>
    /// <remarks>A contribution of 0.04 adds four percentage points.</remarks>
    Probability,

    /// <summary>The natural logarithm of the odds of the positive label.</summary>
    /// <remarks>
    /// For probability <c>p</c> between zero and one, the log odds are <c>ln(p / (1 - p))</c>.
    /// A contribution of <c>ln(2)</c> doubles the odds. The model must return finite log odds.
    /// </remarks>
    LogOdds,
}
