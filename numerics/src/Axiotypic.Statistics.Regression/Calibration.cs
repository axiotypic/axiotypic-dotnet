// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Compares observed and expected successes in equal intervals of probability.</summary>
/// <remarks>
/// The discrepancy adds (observed − expected)² / expected for successes alone, as in chapter 4 of
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>. An empty interval adds zero.
/// A positive observation against a zero expectation gives positive infinity. These are descriptive statistics.
/// Sparse counts and fitting on the same observations complicate a chi-squared interpretation.
/// </remarks>
public sealed class Calibration
{
    private Calibration(ImmutableArray<CalibrationBin> bins)
    {
        Bins = bins;
        foreach (var bin in bins)
        {
            MidpointDiscrepancy += Contribution(bin.Observed, bin.Midpoint);
            FittedDiscrepancy += Contribution(bin.Observed, bin.Fitted);
        }

        static double Contribution(long observed, double expected)
        {
            if (observed == 0)
            {
                return expected;
            }

            var difference = observed - expected;
            return difference * difference / expected;
        }
    }

    /// <summary>Gets all intervals in increasing order, including empty ones.</summary>
    public ImmutableArray<CalibrationBin> Bins { get; }

    /// <summary>Gets the discrepancy using the interval midpoints.</summary>
    public double MidpointDiscrepancy { get; }

    /// <summary>Gets the discrepancy using the individual fitted probabilities.</summary>
    public double FittedDiscrepancy { get; }

    /// <summary>Groups the training observations by tenths of fitted probability.</summary>
    /// <exception cref="InvalidOperationException">The fit has no training observations.</exception>
    public static Calibration FixedBins(BinomialFit fit) => FixedBins(fit, 10);

    /// <summary>Groups the training observations by their fitted probabilities.</summary>
    /// <exception cref="InvalidOperationException">The fit has no training observations.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of intervals is outside 1 to 1,000,000.</exception>
    public static Calibration FixedBins(BinomialFit fit, int binCount)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return FixedBins((BinomialResponse)fit.Specification.Response, fit.FittedValues, binCount);
    }

    /// <summary>Groups observations by predicted probability, for example on held-out data.</summary>
    /// <param name="response">Observed successes and trials, with no missing counts.</param>
    /// <param name="probabilities">One probability per row. The method retains only the totals.</param>
    /// <param name="binCount">Number of intervals. A shared boundary belongs to the interval on the right.</param>
    /// <exception cref="ArgumentException">A count is missing or the lengths differ.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A probability is outside [0, 1] or the number of intervals is outside
    /// 1 to 1,000,000.</exception>
    public static Calibration FixedBins(BinomialResponse response, ReadOnlySpan<double> probabilities, int binCount)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(binCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(binCount, 1_000_000);
        if (probabilities.Length != response.Count)
        {
            throw new ArgumentException("Supply one probability per row.", nameof(probabilities));
        }

        if (response.MissingSuccesses.Contains(true) || response.MissingTrials.Contains(true))
        {
            throw new ArgumentException("Supply complete counts.", nameof(response));
        }

        var bins = ImmutableArray.CreateBuilder<CalibrationBin>(binCount);
        for (var i = 0; i < binCount; i++)
        {
            bins.Add(new((double)i / binCount, (double)(i + 1) / binCount, 0, 0, 0));
        }

        for (var i = 0; i < probabilities.Length; i++)
        {
            var p = probabilities[i];
            if (!(p is >= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(probabilities), $"Row {i} needs a probability.");
            }

            // Multiplication can round a neighbor onto a boundary, or an exact boundary down.
            var index = Math.Min((int)(p * binCount), binCount - 1);
            if (p < bins[index].Lower)
            {
                index--;
            }
            else if (p >= bins[index].Upper && index < binCount - 1)
            {
                index++;
            }

            var bin = bins[index];
            var trials = response.Trials[i];
            bins[index] = new(bin.Lower, bin.Upper, bin.Trials + trials, bin.Observed + response.Successes[i],
                Math.FusedMultiplyAdd(p, trials, bin.Fitted));
        }

        return new Calibration(bins.MoveToImmutable());
    }
}
