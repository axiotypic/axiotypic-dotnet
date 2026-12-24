// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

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
        double[] scaled = [.. predictions.Select(p => p.ScaledError).Where(e => !double.IsNaN(e))];
        bool[] held = [.. predictions.Select(p => p.IsHeld).OfType<bool>()];
        Count = predictions.Count(p => !double.IsNaN(p.Outcome));
        MeanAbsoluteError = GetMeanAbsoluteError(predictions, Count);
        ScaledCount = scaled.Length;
        MeanAbsoluteScaledError = History.Mean(scaled);
        CoverageCount = held.Length;
        Coverage = held.Length == 0 ? double.NaN : (double)held.Count(h => h) / held.Length;
    }

    /// <summary>Gets the forecasts, including any whose outcome is missing.</summary>
    public IReadOnlyList<BacktestPrediction> Predictions { get; }

    /// <summary>Gets the number of forecasts whose outcome is known.</summary>
    public int Count { get; }

    /// <summary>
    /// Gets the mean size of the errors, in the unit of the series. NaN if no outcome is known, and infinite if the mean
    /// or the outcome of a total is too large for a <see cref="double"/>.
    /// </summary>
    /// <remarks>
    /// The differences between the outcomes and the forecasts are added exactly, and only the mean is rounded. Two
    /// methods with equal errors therefore get equal means. A total is already a rounded sum, of the forecasts and of
    /// the outcomes alike.
    /// </remarks>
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
    /// Gets the share of the outcomes that the range held, from 0 to 1. NaN if <see cref="CoverageCount"/> is zero. For a
    /// good range it is close to <see cref="BacktestReport.Level"/>.
    /// </summary>
    public double Coverage { get; }

    /// <summary>
    /// Gets the number of forecasts in <see cref="Coverage"/>. It leaves out a forecast if
    /// <see cref="BacktestPrediction.IsHeld"/> is <see langword="null"/>: with no known outcome, no range, or numbers too
    /// large to compare.
    /// </summary>
    public int CoverageCount { get; }

    private static double GetMeanAbsoluteError(BacktestPrediction[] predictions, int count)
    {
        if (count == 0)
        {
            return double.NaN;
        }

        var sum = new ExactProductSum();
        foreach (var prediction in predictions)
        {
            if (double.IsInfinity(prediction.Outcome))
            {
                return double.PositiveInfinity;
            }

            if (!double.IsNaN(prediction.Outcome))
            {
                var error = new ExactProductSum();
                error.AddProduct(prediction.Outcome, 1.0);
                error.AddProduct(prediction.Point, -1.0);
                sum.AddMagnitude(error);
            }
        }

        return sum.GetSum(count);
    }
}
