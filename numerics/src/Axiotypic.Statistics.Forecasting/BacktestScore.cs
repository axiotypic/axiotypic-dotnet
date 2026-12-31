// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>How close a group of past forecasts came to the outcomes.</summary>
/// <remarks>
/// Forecasts from neighboring starting points share much of their history and can predict the same periods. A score
/// from 24 such forecasts can give less evidence than one from 24 separate trials.
/// </remarks>
public sealed class BacktestScore
{
    private BacktestScore(IReadOnlyList<BacktestPrediction> predictions, in Sums sums)
    {
        Predictions = predictions;
        Count = sums.Count;
        ScaledCount = sums.ScaledCount;
        CoverageCount = sums.CoverageCount;
        MeanAbsoluteError = Mean(sums.Errors, Count, sums.Infinite);
        MeanAbsoluteScaledError = Mean(sums.ScaledErrors, ScaledCount, sums.ScaledInfinite);
        Coverage = CoverageCount == 0 ? double.NaN : (double)sums.Held / CoverageCount;

        static double Mean(ExactProductSum sum, int count, bool infinite) =>
            count == 0 ? double.NaN : infinite ? double.PositiveInfinity : sum.GetSum(count);
    }

    internal static BacktestScore FromTotals(BacktestPrediction[] totals) =>
        new(ImmutableCollectionsMarshal.AsImmutableArray(totals), new Sums(totals));

    // The caller gives up the array. Each period uses a slice of the same predictions that Overall lists.
    internal static (BacktestScore Overall, IReadOnlyList<BacktestScore> Periods) FromPeriods(
        BacktestPrediction[] predictions, int origins)
    {
        var periods = new BacktestScore[predictions.Length / origins];
        var overall = new Sums();
        for (var ahead = 0; ahead < periods.Length; ahead++)
        {
            var slice = new ArraySegment<BacktestPrediction>(predictions, ahead * origins, origins);
            var sums = new Sums(slice.AsSpan());
            periods[ahead] = new BacktestScore(new PeriodPredictions(slice), sums);
            overall.Add(sums);
        }

        var score = new BacktestScore(ImmutableCollectionsMarshal.AsImmutableArray(predictions), overall);
        return (score, ImmutableCollectionsMarshal.AsImmutableArray(periods));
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
    /// The sum of absolute differences is exact. Only the mean is rounded, so a tie stays a tie. For totals, the
    /// forecast and outcome may already be rounded.
    /// </remarks>
    public double MeanAbsoluteError { get; }

    /// <summary>
    /// Gets the mean absolute error after scaling each miss by the mean absolute change between consecutive periods
    /// in its history. NaN if <see cref="ScaledCount"/> is zero. An individual scaled error can exceed the range of a
    /// <see cref="double"/> while its mean is finite.
    /// </summary>
    /// <remarks>
    /// This lets you compare series of different sizes. Each forecast uses the changes before its own starting point.
    /// Forecasts further ahead often miss by more, so compare the score with a simple forecast for the same periods.
    /// See Hyndman and Koehler (2006), https://doi.org/10.1016/j.ijforecast.2006.03.001.
    /// </remarks>
    public double MeanAbsoluteScaledError { get; }

    /// <summary>
    /// Gets the number of forecasts in <see cref="MeanAbsoluteScaledError"/>. It leaves out a forecast if the outcome
    /// is missing or <see cref="BacktestPrediction.PastChange"/> is zero, infinite or NaN.
    /// </summary>
    public int ScaledCount { get; }

    /// <summary>
    /// Gets the share of outcomes that fell in their ranges, from 0 to 1. NaN if <see cref="CoverageCount"/> is zero.
    /// Compare this share with <see cref="BacktestReport.Level"/>. A small sample can give a very different share.
    /// </summary>
    public double Coverage { get; }

    /// <summary>
    /// Gets the number of forecasts in <see cref="Coverage"/>. It leaves out a forecast if
    /// <see cref="BacktestPrediction.IsHeld"/> is <see langword="null"/>: with no known outcome, no range, or numbers too
    /// large to compare.
    /// </summary>
    public int CoverageCount { get; }

    // ArraySegment exposes the array and a writable indexer. Only expose its read operations.
    private sealed class PeriodPredictions(ArraySegment<BacktestPrediction> slice) : IReadOnlyList<BacktestPrediction>
    {
        public int Count => slice.Count;

        public BacktestPrediction this[int index] => slice[index];

        public IEnumerator<BacktestPrediction> GetEnumerator() => slice.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private struct Sums
    {
        public ExactProductSum Errors;
        public ExactProductSum ScaledErrors;
        public bool Infinite;
        public bool ScaledInfinite;
        public int Count;
        public int ScaledCount;
        public int CoverageCount;
        public int Held;

        public Sums(ReadOnlySpan<BacktestPrediction> predictions)
        {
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
                        Held++;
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
                    Infinite = true;
                    ScaledInfinite |= hasScale;
                    continue;
                }

                var error = ExactProductSum.Difference(prediction.Outcome, prediction.Point);
                Errors.AddMagnitude(error);
                if (hasScale && error.Sign != 0)
                {
                    // A ratio can overflow or lose digits near zero even when its mean is representable.
                    if (double.IsNormal(scaled))
                    {
                        ScaledErrors.AddProduct(scaled, 1.0);
                    }
                    else
                    {
                        var (value, exponent) = error.GetNormalizedSum(prediction.PastChange);
                        ScaledErrors.AddProduct(Math.Abs(value), 1.0, exponent);
                    }
                }
            }
        }

        // Combining rounded means would lose ties and could turn a finite overall mean into infinity.
        public void Add(in Sums period)
        {
            Errors.Add(period.Errors);
            ScaledErrors.Add(period.ScaledErrors);
            Infinite |= period.Infinite;
            ScaledInfinite |= period.ScaledInfinite;
            Count += period.Count;
            ScaledCount += period.ScaledCount;
            CoverageCount += period.CoverageCount;
            Held += period.Held;
        }
    }
}
