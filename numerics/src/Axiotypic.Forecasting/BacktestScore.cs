// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Forecasting;

/// <summary>How close a group of past forecasts came to the outcomes.</summary>
/// <remarks>
/// Forecasts from neighboring starting points share most of their history and most of their outcomes. They are not
/// independent, so a score from 24 of them says far less than one from 24 separate trials.
/// </remarks>
public sealed class BacktestScore
{
    internal BacktestScore(BacktestPrediction[] predictions)
    {
        Predictions = ImmutableCollectionsMarshal.AsImmutableArray(predictions);
        double[] errors = [.. predictions.Select(p => Math.Abs(p.Error)).Where(e => !double.IsNaN(e))];
        double[] scaled = [.. predictions.Select(p => p.ScaledError).Where(e => !double.IsNaN(e))];
        bool[] held = [.. predictions.Select(p => p.IsHeld).OfType<bool>()];
        Count = errors.Length;
        MeanAbsoluteError = History.Mean(errors);
        ScaledCount = scaled.Length;
        MeanAbsoluteScaledError = History.Mean(scaled);
        Coverage = held.Length == 0 ? double.NaN : (double)held.Count(h => h) / held.Length;
    }

    /// <summary>Gets the forecasts, including any whose outcome is missing.</summary>
    public IReadOnlyList<BacktestPrediction> Predictions { get; }

    /// <summary>Gets the number of forecasts whose outcome is known.</summary>
    public int Count { get; }

    /// <summary>
    /// Gets the mean size of the errors, in the unit of the series. NaN if no outcome is known, and infinite if an error
    /// is too large for a <see cref="double"/>.
    /// </summary>
    public double MeanAbsoluteError { get; }

    /// <summary>
    /// Gets the mean of the errors after each is divided by the mean change from one period to the next in its own
    /// history. NaN if <see cref="ScaledCount"/> is zero.
    /// </summary>
    /// <remarks>
    /// It has no unit, so it can compare series of different sizes. A value of 1 means that the forecasts missed by as
    /// much as the series used to move in one period. Forecasts further ahead normally miss by more, so a value above 1
    /// does not show that a method is poor. Compare it with the value for a simple forecast. See Hyndman and Koehler
    /// (2006), https://doi.org/10.1016/j.ijforecast.2006.03.001.
    /// </remarks>
    public double MeanAbsoluteScaledError { get; }

    /// <summary>
    /// Gets the number of forecasts in <see cref="MeanAbsoluteScaledError"/>. It leaves out a forecast if its
    /// <see cref="BacktestPrediction.PastChange"/> is zero, infinite or NaN, because there is then nothing to divide by.
    /// </summary>
    public int ScaledCount { get; }

    /// <summary>
    /// Gets the share of the outcomes that the range held, from 0 to 1. NaN if the method gave no ranges or no outcome is
    /// known. For a good range it is close to <see cref="BacktestReport.Level"/>.
    /// </summary>
    public double Coverage { get; }
}
