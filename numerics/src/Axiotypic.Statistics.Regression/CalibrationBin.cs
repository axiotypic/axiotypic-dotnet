// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Observed and expected successes in a fixed interval of probabilities.</summary>
/// <param name="Lower">Inclusive lower limit.</param>
/// <param name="Upper">Exclusive upper limit, except that the last interval includes one.</param>
/// <param name="Trials">Number of trials, including all trials of grouped observations.</param>
/// <param name="Observed">Number of successes.</param>
/// <param name="Fitted">Sum of fitted probabilities over trials.</param>
public readonly record struct CalibrationBin(double Lower, double Upper, long Trials, long Observed, double Fitted)
{
    /// <summary>Gets the expected count if each trial has probability halfway between the limits.</summary>
    public double Midpoint => Trials * ((Lower + Upper) / 2);

    /// <summary>Gets the observed proportion, or NaN in an empty interval.</summary>
    public double Proportion => (double)Observed / Trials;
}
