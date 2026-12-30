// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>The scale on which predictions are averaged and contributions add up.</summary>
/// <remarks>
/// For binary classification, the base value is the mean of the scores on the chosen scale.
/// Averaging log odds can give a different result from taking the log odds of the mean probability.
/// To explain a change in probability, choose <see cref="Probability"/> before calculating contributions.
/// Converting each log odds contribution separately to a probability does not preserve their sum.
/// </remarks>
public enum ShapOutput
{
    /// <summary>The regressor's prediction.</summary>
    Prediction,

    /// <summary>The probability of the positive label, from zero to one.</summary>
    /// <remarks>For example, a change from 0.20 to 0.24 adds four percentage points. The contribution
    /// is 0.04. That same change represents a 20% increase relative to the starting probability.</remarks>
    Probability,

    /// <summary>The natural logarithm of the odds of the positive label.</summary>
    /// <remarks>
    /// For probability <c>p</c> between zero and one, the log odds are <c>ln(p / (1 - p))</c>.
    /// A contribution of <c>ln(2)</c> doubles the odds. For example, odds of 1 to 1 become 2 to 1,
    /// moving the probability from 1/2 to 2/3. The model must return finite log odds even when
    /// <see cref="Probability"/> would accept a score of zero or one.
    /// </remarks>
    LogOdds,
}
