// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Modeling;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics.Regression;

/// <summary>A refit in bootstrap stream order or jackknife omission order.</summary>
public sealed class PairsBootstrapReplicate
{
    private readonly double[]? _estimates;

    internal PairsBootstrapReplicate(FitStatus? status, double[]? estimates)
        => (Status, _estimates) = (status, estimates);

    /// <summary>Gets the fit status, or null when arithmetic failed before a fit was available.</summary>
    public FitStatus? Status { get; }
    /// <summary>Whether the refit and all requested estimates succeeded.</summary>
    public bool Succeeded => _estimates is not null;
    /// <summary>Gets the estimates in label order, empty when the replicate failed.</summary>
    public ReadOnlySpan<double> Estimates => _estimates;

    internal void Replace(int index, double estimate) => _estimates?[index] = estimate;
}

/// <summary>Marginal confidence intervals from resampling independent observation rows with replacement.</summary>
public sealed class PairsBootstrap
{
    // A replicate keeps its value if it is this near to the more accurate one, in bootstrap standard errors.
    private const double SmallestMovement = RegressionFit.LargestMovement / 10;

    private PairsBootstrap(ulong seed, IReadOnlyList<string> labels, BootstrapResult[] intervals,
        PairsBootstrapReplicate[] replicates, PairsBootstrapReplicate[] jackknife)
    {
        Seed = seed;
        Labels = labels;
        Intervals = ImmutableCollectionsMarshal.AsImmutableArray(intervals);
        Replicates = ImmutableCollectionsMarshal.AsImmutableArray(replicates);
        Jackknife = ImmutableCollectionsMarshal.AsImmutableArray(jackknife);
        Failed = replicates.Count(item => !item.Succeeded);
        FailedJackknife = jackknife.Count(item => !item.Succeeded);
    }

    /// <summary>Gets the seed used for resampling.</summary>
    public ulong Seed { get; }
    /// <summary>Gets coefficient names or contrast row labels.</summary>
    public IReadOnlyList<string> Labels { get; }
    /// <summary>Gets the intervals in label order.</summary>
    public IReadOnlyList<BootstrapResult> Intervals { get; }
    /// <summary>Gets all bootstrap refits, including failures, in replicate order.</summary>
    public IReadOnlyList<PairsBootstrapReplicate> Replicates { get; }
    /// <summary>Gets delete-one refits in observation order for BCa, otherwise empty.</summary>
    public IReadOnlyList<PairsBootstrapReplicate> Jackknife { get; }
    /// <summary>Gets the number of failed bootstrap replicates.</summary>
    public int Failed { get; }
    /// <summary>Gets the number of failed jackknife replicates.</summary>
    public int FailedJackknife { get; }

    /// <summary>Refits the sampled rows once for all coefficients or for the supplied contrast rows.</summary>
    /// <remarks>
    /// Keeps training transformations and levels fixed. Use only with independent sampling units.
    /// A failed bootstrap replicate gives NaN limits and standard errors. A failed delete-one refit
    /// invalidates the BCa limits. See Efron and Tibshirani (1993), An Introduction to the Bootstrap,
    /// chapters 9 and 14.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The fit was loaded from a file, or rounding could change an interval by more
    /// than 0.01 standard errors.</exception>
    public static PairsBootstrap ConfidenceIntervals(RegressionFit fit, int replicates, ulong seed,
        Contrast? contrast = null, double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentOutOfRangeException.ThrowIfLessThan(replicates, 2);
        if (contrast is not null && contrast.Schema != fit.Schema)
        {
            throw new ArgumentException("Use a contrast from the fitted schema.", nameof(contrast));
        }

        StudentTInference.ValidateLevel(level);

        if (!Enum.IsDefined(method))
        {
            throw new ArgumentOutOfRangeException(nameof(method));
        }

        if (!Enum.IsDefined(alternative))
        {
            throw new ArgumentOutOfRangeException(nameof(alternative));
        }

        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = maxDegreeOfParallelism,
        };
        cancellationToken.ThrowIfCancellationRequested();
        // A fit without its training rows fails here, before any parallel work can wrap the error.
        var spec = fit.Specification;
        var restore = fit is GaussianFit { KeepsOffsets: true };
        var n = fit.ObservationCount;
        var bca = method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated;
        if (bca && n < 2)
        {
            throw new ArgumentException("BCa requires at least two observations.", nameof(fit));
        }

        var estimates = Evaluate(fit.Coefficients, contrast);
        var original = GetDifferences(fit, spec, contrast, restore, estimates);
        var labels = contrast?.Labels ?? fit.Schema.Columns.Select(c => c.DisplayName).ToImmutableArray();
        var samples = new PairsBootstrapReplicate[replicates];
        var jackknife = new PairsBootstrapReplicate[bca ? n : 0];
        var sampleDifferences = new Differences?[samples.Length];
        var jackknifeDifferences = new Differences?[jackknife.Length];
        Parallel.For(0, samples.Length, options, i =>
        {
            // PAIR occupies a separate Philox seed domain from parametric bootstrap and Bayesian sampling.
            var rng = new Philox(((UInt128)0x50414952 << 96) | seed, (uint)i);
            var indices = new int[n];
            for (var j = 0; j < n; j++)
            {
                indices[j] = rng.NextInt32(n);
            }

            (samples[i], sampleDifferences[i]) = Refit(spec, indices, contrast, restore, estimates);
        });

        Parallel.For(0, jackknife.Length, options, omitted =>
        {
            var indices = new int[n - 1];
            for (var j = 0; j < indices.Length; j++)
            {
                indices[j] = j < omitted ? j : j + 1;
            }

            (jackknife[omitted], jackknifeDifferences[omitted]) = Refit(spec, indices, contrast, restore, estimates);
        });

        var intervals = new BootstrapResult[estimates.Length];
        var column = new double[samples.Length];
        var deleted = new double[jackknife.Length];
        var differences = new double[samples.Length];
        var deletedDifferences = new double[jackknife.Length];
        for (var j = 0; j < estimates.Length; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CopyColumn(samples, j, column);
            CopyColumn(jackknife, j, deleted);
            intervals[j] = Bootstrap.ConfidenceIntervalFromReplicates(estimates[j], column,
                level, method, alternative, deleted);

            // A failed refit leaves no standard error.
            if (!double.IsFinite(intervals[j].StandardError))
            {
                continue;
            }

            // The differences from the reported estimate have more digits than the estimates.
            var origin = estimates[j];
            double[] estimate = [original.Values[j]];
            var rounding = Math.Max(original.Errors[j], Math.Max(CopyColumn(sampleDifferences, j, differences),
                CopyColumn(jackknifeDifferences, j, deletedDifferences)));
            var error = SpanPrimitives.StandardDeviation(differences);
            if (!IsNegligible(rounding, error, fit, contrast, j, origin))
            {
                throw CreateRoundingException(labels[j]);
            }

            // BCa counts the replicates below the estimate, so rounding must not take one to the other side. It must not separate
            // estimates that are equal either. So a replicate that hardly moved keeps its value.
            if (!bca || !HaveCrossed(column, sampleDifferences, original, j, origin))
            {
                var moved = HaveMoved(estimate, [origin], origin, error) | HaveMoved(differences, column, origin, error) |
                    HaveMoved(deletedDifferences, deleted, origin, bca ? SpanPrimitives.StandardDeviation(deletedDifferences) : 0);
                if (!moved)
                {
                    continue;
                }
            }

            var accurate = Bootstrap.ConfidenceIntervalFromReplicates(estimate[0], differences, level, method, alternative,
                deletedDifferences);
            if (IsNear(intervals[j], accurate, origin))
            {
                continue;
            }

            // Rounding could have put a replicate that is very near to the estimate on either side of it. Try both, unless the
            // standard error itself is only rounding. A limit does not show a change that is less than the step between doubles.
            if (bca && rounding <= RegressionFit.LargestMovement * error)
            {
                var spacing = Math.BitIncrement(Math.Abs(origin)) - Math.Abs(origin);
                foreach (var side in new[] { Math.BitDecrement(estimate[0]), Math.BitIncrement(estimate[0]) })
                {
                    for (var i = 0; i < column.Length; i++)
                    {
                        column[i] = GetSide(sampleDifferences[i]!, original, j) == 0 ? side : differences[i];
                    }

                    var other = Bootstrap.ConfidenceIntervalFromReplicates(estimate[0], column, level, method, alternative,
                        deletedDifferences);
                    if (!IsNear(other, accurate, 0, spacing))
                    {
                        throw CreateRoundingException(labels[j]);
                    }
                }
            }

            intervals[j] = accurate with
            {
                Estimate = origin + accurate.Estimate,
                Lower = origin + accurate.Lower,
                Upper = origin + accurate.Upper,
            };
            ReplaceColumn(samples, j, differences, origin);
            ReplaceColumn(jackknife, j, deletedDifferences, origin);
        }

        return new PairsBootstrap(seed, labels, intervals, samples, jackknife);
    }

    private static void CopyColumn(PairsBootstrapReplicate[] samples, int j, Span<double> destination)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            destination[i] = samples[i].Succeeded ? samples[i].Estimates[j] : double.NaN;
        }
    }

    // Returns the most that rounding could have changed one of the differences.
    private static double CopyColumn(Differences?[] refits, int j, Span<double> destination)
    {
        var error = 0.0;
        for (var i = 0; i < refits.Length; i++)
        {
            destination[i] = refits[i] is { } refit ? refit.Values[j] : double.NaN;
            error = Math.Max(error, refits[i]?.Errors[j] ?? 0);
        }

        return error;
    }

    private static void ReplaceColumn(PairsBootstrapReplicate[] replicates, int j, ReadOnlySpan<double> differences, double origin)
    {
        for (var i = 0; i < replicates.Length; i++)
        {
            replicates[i].Replace(j, origin + differences[i]);
        }
    }

    private static double[] Evaluate(CoefficientVector coefficients, Contrast? contrast) =>
        contrast is null ? coefficients.AsReadOnlySpan().ToArray() : contrast.Evaluate(coefficients);

    private static Differences GetDifferences(RegressionFit fit, RegressionSpec spec, Contrast? contrast, bool restore,
        double[] origins)
    {
        // If the columns nearly depend on each other, a fit can need the correction although one number for each coefficient has
        // enough digits.
        if (fit is GaussianFit { IsCorrected: false } gaussian && !(gaussian.LimitEstimateError().Error <= GaussianFit.SmallError) &&
            GeneralizedLinearModel.FitCore(spec, correct: true, restore, allowed: 0).Value is RegressionFit corrected)
        {
            fit = corrected;
        }

        var errors = new double[origins.Length];
        return new(fit.EstimateDifferences(contrast, origins, errors), errors);
    }

    // Finds whether rounding took a replicate to the other side of the estimate.
    private static bool HaveCrossed(ReadOnlySpan<double> estimates, Differences?[] samples, Differences original, int row,
        double origin)
    {
        for (var i = 0; i < estimates.Length; i++)
        {
            var side = GetSide(samples[i]!, original, row);
            if (side != 0 && side != Math.Sign(estimates[i] - origin))
            {
                return true;
            }
        }

        return false;
    }

    // Returns -1 if a replicate is below the estimate and 1 if it is above. Returns 0 if rounding could be all that separates
    // them.
    private static int GetSide(Differences sample, Differences original, int row)
    {
        var distance = sample.Values[row] - original.Values[row];
        return Math.Abs(distance) > sample.Errors[row] + original.Errors[row] ? Math.Sign(distance) : 0;
    }

    // A failed refit gives NaN, which stays.
    private static bool HaveMoved(Span<double> differences, ReadOnlySpan<double> estimates, double origin, double error)
    {
        var moved = false;
        for (var i = 0; i < differences.Length; i++)
        {
            var reported = estimates[i] - origin;
            if (Math.Abs(differences[i] - reported) > SmallestMovement * error)
            {
                moved = true;
            }
            else
            {
                differences[i] = reported;
            }
        }

        return moved;
    }

    private static InvalidOperationException CreateRoundingException(string label) =>
        new($"Rounding could change the interval of '{label}', because the fit adds up terms that are far larger than its " +
            "standard error. " + RegressionFit.OriginAdvice + RegressionFit.RepeatAdvice);

    private static bool IsNegligible(double rounding, double error, RegressionFit fit, Contrast? contrast, int row, double estimate)
    {
        // If every refit gives the same number, the interval has no width.
        if (rounding <= RegressionFit.LargestMovement * error || error == 0)
        {
            return true;
        }

        // If the model fits almost exactly, the responses have no noise except their own rounding, and the interval has no
        // other width. Then allow what a change of a few last digits in every response could do.
        var weights = new double[fit.Rank];
        if (contrast is null)
        {
            weights[row] = 1;
        }
        else
        {
            contrast.RowSpan(row).CopyTo(weights);
        }

        var noise = fit.GetRoundingNoise(weights);
        return error <= noise &&
            rounding <= 8 * Math.Sqrt(fit.ObservationCount) * noise + 4 * RegressionFit.UnitRoundoff * Math.Abs(estimate);
    }

    // The accurate interval is one of differences from the origin.
    private static bool IsNear(BootstrapResult reported, BootstrapResult accurate, double origin, double spacing = 0)
    {
        return IsClose(reported.Estimate - origin, accurate.Estimate) && IsClose(reported.StandardError, accurate.StandardError) &&
            IsClose(reported.Lower - origin, accurate.Lower) && IsClose(reported.Upper - origin, accurate.Upper);

        // Limits can be infinite or NaN.
        bool IsClose(double a, double b) =>
            a.Equals(b) || Math.Abs(a - b) <= RegressionFit.LargestMovement * accurate.StandardError + spacing;
    }

    private static (PairsBootstrapReplicate Replicate, Differences? Differences) Refit(RegressionSpec spec,
        ReadOnlySpan<int> indices, Contrast? contrast, bool restore, double[] origins)
    {
        FitStatus? status = null;
        try
        {
            // If the fit to all the rows keeps the digits that the offsets take from the response, these do too.
            var rows = spec.SelectRows(indices);
            var fit = GeneralizedLinearModel.FitCore(rows, correct: true, restore);
            status = fit.Status;
            if (fit.Value is not RegressionFit refit)
            {
                return (new(status, null), null);
            }

            // The replicate comes from one number for each coefficient, and the difference from two.
            var first = refit is GaussianFit gaussian ? gaussian.GetFirstCoefficients() : refit.Coefficients;
            return (new(status, Evaluate(first, contrast)), GetDifferences(refit, rows, contrast, restore, origins));
        }
        catch (ArithmeticException)
        {
            return (new(status, null), null);
        }
    }

    // How far each estimate is from the reported one, and the most that rounding could have changed that.
    private sealed record Differences(double[] Values, double[] Errors);
}
