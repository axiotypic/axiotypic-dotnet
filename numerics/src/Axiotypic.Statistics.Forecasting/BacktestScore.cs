// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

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
        var errors = new ExactProductSum();
        var scaledErrors = new ExactProductSum();
        var infinite = false;
        var scaledInfinite = false;
        var held = 0;
        foreach (var prediction in predictions)
        {
            if (double.IsNaN(prediction.Outcome))
            {
                continue;
            }

            Count++;
            if (prediction.IsHeld is bool inside)
            {
                CoverageCount++;
                if (inside)
                {
                    held++;
                }
            }

            var scaled = prediction.ScaledError;
            var hasScale = !double.IsNaN(scaled);
            if (hasScale)
            {
                ScaledCount++;
            }

            // An infinite outcome is an already rounded total. Its size cannot be recovered.
            if (double.IsInfinity(prediction.Outcome))
            {
                infinite = true;
                scaledInfinite |= hasScale;
                continue;
            }

            var error = new ExactProductSum();
            error.AddProduct(prediction.Outcome, 1.0);
            error.AddProduct(prediction.Point, -1.0);
            errors.AddMagnitude(error);
            if (hasScale && error.Sign != 0)
            {
                // A ratio can overflow or lose digits near zero even when its mean is representable.
                if (double.IsNormal(scaled))
                {
                    scaledErrors.AddProduct(scaled, 1.0);
                }
                else
                {
                    var (value, exponent) = error.GetNormalizedSum(prediction.PastChange);
                    scaledErrors.AddProduct(Math.Abs(value), 1.0, exponent);
                }
            }
        }

        MeanAbsoluteError = Mean(errors, Count, infinite);
        MeanAbsoluteScaledError = Mean(scaledErrors, ScaledCount, scaledInfinite);
        Coverage = CoverageCount == 0 ? double.NaN : (double)held / CoverageCount;

        static double Mean(ExactProductSum sum, int count, bool infinite) =>
            count == 0 ? double.NaN : infinite ? double.PositiveInfinity : sum.GetSum(count);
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
    /// history. NaN if <see cref="ScaledCount"/> is zero. An individual scaled error can exceed the range of a
    /// <see cref="double"/> while its mean is finite.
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
}
