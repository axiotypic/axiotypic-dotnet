// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What the two tails of the predictive percentiles suggest about the predictions.</summary>
public enum CalibrationDirection
{
    /// <summary>The test did not reject an even spread, or the tails do not support a direction.</summary>
    Unclear,
    /// <summary>Too many observations lie near the middle of their predictions.</summary>
    TooWide,
    /// <summary>Too many observations lie in both tails of their predictions.</summary>
    TooNarrow,
    /// <summary>The observations tend to fall below their predictions.</summary>
    TooHigh,
    /// <summary>The observations tend to fall above their predictions.</summary>
    TooLow,
}
