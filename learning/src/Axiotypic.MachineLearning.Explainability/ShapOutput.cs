// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>The scale on which predictions are averaged and contributions add up.</summary>
public enum ShapOutput
{
    /// <summary>The regressor's prediction.</summary>
    Prediction,
    /// <summary>The probability of the positive label, from zero to one.</summary>
    Probability,
    /// <summary>The natural logarithm of the odds of the positive label.</summary>
    LogOdds,
}
