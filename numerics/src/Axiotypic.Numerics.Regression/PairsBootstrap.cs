// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Modeling;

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
}

/// <summary>Marginal confidence intervals from resampling independent observation rows with replacement.</summary>
public sealed class PairsBootstrap
{
    // A replicate keeps its value if rounding moved it by less than this part of the standard error.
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
    /// Keeps training transformations and levels fixed. Use only with independent sampling units, and
    /// <see cref="BlockBootstrap"/> if nearby rows depend on each other.
    /// A failed bootstrap replicate gives NaN limits and standard errors. A failed delete-one refit
    /// invalidates the BCa limits. See Efron and Tibshirani (1993), An Introduction to the Bootstrap,
    /// chapters 9 and 14.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The fit was loaded from a file, or rounding in the refits could change an
    /// interval.</exception>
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
        var n = fit.ObservationCount;
        var bca = method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated;
        if (bca && n < 2)
        {
            throw new ArgumentException("BCa requires at least two observations.", nameof(fit));
        }

        var estimates = Evaluate(fit, contrast);
        var labels = contrast?.Labels ?? fit.Schema.Columns.Select(c => c.DisplayName).ToImmutableArray();
        var samples = new PairsBootstrapReplicate[replicates];
        var jackknife = new PairsBootstrapReplicate[bca ? n : 0];
        var samplesAgain = new double[]?[samples.Length];
        var jackknifeAgain = new double[]?[jackknife.Length];
        Parallel.For(0, samples.Length, options, i =>
        {
            // PAIR occupies a separate Philox seed domain from parametric bootstrap and Bayesian sampling.
            var rng = new Philox(((UInt128)0x50414952 << 96) | seed, (uint)i);
            var indices = new int[n];
            for (var j = 0; j < n; j++)
            {
                indices[j] = rng.NextInt32(n);
            }

            (samples[i], samplesAgain[i]) = Refit(spec, indices, contrast);
        });

        Parallel.For(0, jackknife.Length, options, omitted =>
        {
            var indices = new int[n - 1];
            for (var j = 0; j < indices.Length; j++)
            {
                indices[j] = j < omitted ? j : j + 1;
            }

            (jackknife[omitted], jackknifeAgain[omitted]) = Refit(spec, indices, contrast);
        });

        var intervals = GetIntervals(fit, contrast, labels, estimates, new Refits(samples, samplesAgain),
            new Refits(jackknife, jackknifeAgain), level, method, alternative, cancellationToken);
        return new PairsBootstrap(seed, labels, intervals, samples, jackknife);
    }

    /// <summary>Refits in order, each with its estimates from other rounding, or null for a failed refit.</summary>
    internal readonly record struct Refits(PairsBootstrapReplicate[] Replicates, double[]?[] Again);

    /// <summary>Gets an interval for each estimate, or refuses one that rounding in the refits could change.</summary>
    /// <remarks>It does not depend on how the rows of each refit were drawn.</remarks>
    internal static BootstrapResult[] GetIntervals(RegressionFit fit, Contrast? contrast, IReadOnlyList<string> labels,
        double[] estimates, Refits samples, Refits jackknife, double level, BootstrapIntervalMethod method,
        AlternativeHypothesis alternative, CancellationToken cancellationToken)
    {
        var estimatesAgain = fit.EstimateAgain(contrast);
        var intervals = new BootstrapResult[estimates.Length];
        var column = new double[samples.Replicates.Length];
        var deleted = new double[jackknife.Replicates.Length];
        for (var j = 0; j < estimates.Length; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CopyColumn(samples.Replicates, j, column);
            CopyColumn(jackknife.Replicates, j, deleted);
            intervals[j] = Bootstrap.ConfidenceIntervalFromReplicates(estimates[j], column,
                level, method, alternative, deleted);

            // Rounding of the last digits must not separate estimates that are equal, because BCa counts those below the
            // reported one. So a replicate that hardly moved keeps its value.
            var error = intervals[j].StandardError;
            var spacing = 4 * RegressionFit.UnitRoundoff * Math.Abs(estimates[j]);
            var estimate = estimates.AsSpan(j, 1).ToArray();
            var changed = ReplaceRounded(estimate, [estimatesAgain], j, error, spacing) |
                ReplaceRounded(column, samples.Again, j, error, spacing) |
                (deleted.Length > 0 && ReplaceRounded(deleted, jackknife.Again, j, SpanPrimitives.StandardDeviation(deleted), spacing));
            if (changed && !IsNear(intervals[j], Bootstrap.ConfidenceIntervalFromReplicates(estimate[0], column, level,
                method, alternative, deleted), spacing, fit, contrast, j))
            {
                throw new InvalidOperationException($"Rounding could change the interval of '{labels[j]}', because the fit " +
                    "adds up terms that are far larger than its standard error. " + RegressionFit.OriginAdvice +
                    RegressionFit.RepeatAdvice);
            }
        }

        return intervals;
    }

    private static void CopyColumn(PairsBootstrapReplicate[] samples, int j, Span<double> destination)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            destination[i] = samples[i].Succeeded ? samples[i].Estimates[j] : double.NaN;
        }
    }

    internal static double[] Evaluate(RegressionFit fit, Contrast? contrast) =>
        contrast is null ? fit.Coefficients.AsReadOnlySpan().ToArray() : contrast.Evaluate(fit.Coefficients);

    // Replaces each estimate that differs too much with other rounding. A failed refit gives NaN, which stays.
    private static bool ReplaceRounded(Span<double> estimates, double[]?[] again, int row, double error, double spacing)
    {
        var changed = false;
        for (var i = 0; i < estimates.Length; i++)
        {
            if (again[i] is { } other &&
                Math.Abs(other[row] - estimates[i]) > SmallestMovement * error + spacing)
            {
                estimates[i] = other[row];
                changed = true;
            }
        }

        return changed;
    }

    private static bool IsNear(BootstrapResult reported, BootstrapResult other, double spacing, RegressionFit fit,
        Contrast? contrast, int row)
    {
        var difference = Math.Max(
            Math.Max(GetDifference(reported.Estimate, other.Estimate), GetDifference(reported.StandardError, other.StandardError)),
            Math.Max(GetDifference(reported.Lower, other.Lower), GetDifference(reported.Upper, other.Upper)));
        if (difference <= RegressionFit.LargestMovement * other.StandardError + spacing)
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
        return other.StandardError <= noise && difference <= 8 * Math.Sqrt(fit.ObservationCount) * noise + spacing;

        // Limits can be infinite or NaN.
        static double GetDifference(double a, double b) => a.Equals(b) ? 0 : Math.Abs(a - b);
    }

    internal static (PairsBootstrapReplicate Replicate, double[]? Again) Refit(RegressionSpec spec, ReadOnlySpan<int> indices,
        Contrast? contrast)
    {
        FitStatus? status = null;
        try
        {
            // The coefficients keep one number each, whether or not the fit to all the rows has a correction. The interval
            // is refused if that matters.
            var fit = GeneralizedLinearModel.FitCore(spec.SelectRows(indices), correct: false);
            status = fit.Status;
            return fit.Value is RegressionFit refit
                ? (new(status, Evaluate(refit, contrast)), refit.EstimateAgain(contrast)) : (new(status, null), null);
        }
        catch (ArithmeticException)
        {
            return (new(status, null), null);
        }
    }
}
