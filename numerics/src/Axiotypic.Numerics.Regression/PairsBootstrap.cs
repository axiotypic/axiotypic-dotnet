// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    private PairsBootstrap(ulong seed, IReadOnlyList<string> labels, BootstrapResult[] intervals,
        PairsBootstrapReplicate[] replicates, PairsBootstrapReplicate[] jackknife)
    {
        Seed = seed;
        Labels = labels;
        Intervals = Array.AsReadOnly(intervals);
        Replicates = Array.AsReadOnly(replicates);
        Jackknife = Array.AsReadOnly(jackknife);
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
        var labels = contrast?.Labels ?? Array.AsReadOnly(fit.Schema.Columns.Select(c => c.DisplayName).ToArray());
        var samples = new PairsBootstrapReplicate[replicates];
        var jackknife = new PairsBootstrapReplicate[bca ? n : 0];
        Parallel.For(0, samples.Length, options, i =>
        {
            // PAIR occupies a separate Philox seed domain from parametric bootstrap and Bayesian sampling.
            var rng = new Philox(((UInt128)0x50414952 << 96) | seed, (uint)i);
            var indices = new int[n];
            for (var j = 0; j < n; j++)
            {
                indices[j] = rng.NextInt32(n);
            }

            samples[i] = Refit(spec, indices, contrast);
        });

        Parallel.For(0, jackknife.Length, options, omitted =>
        {
            var indices = new int[n - 1];
            for (var j = 0; j < indices.Length; j++)
            {
                indices[j] = j < omitted ? j : j + 1;
            }

            jackknife[omitted] = Refit(spec, indices, contrast);
        });

        var intervals = new BootstrapResult[estimates.Length];
        var column = new double[samples.Length];
        var deleted = new double[jackknife.Length];
        for (var j = 0; j < estimates.Length; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CopyColumn(samples, j, column);
            CopyColumn(jackknife, j, deleted);
            intervals[j] = Bootstrap.ConfidenceIntervalFromReplicates(estimates[j], column,
                level, method, alternative, deleted);
            RequireDigits(fit, contrast, j, labels[j], intervals[j]);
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

    private static double[] Evaluate(RegressionFit fit, Contrast? contrast) =>
        contrast is null ? fit.Coefficients.AsReadOnlySpan().ToArray() : contrast.Evaluate(fit.Coefficients);

    // Refuses an interval that the rounding in each refit could change. Failed replicates give a standard error of NaN,
    // which passes.
    private static void RequireDigits(RegressionFit fit, Contrast? contrast, int row, string label, BootstrapResult interval)
    {
        var coefficients = fit.Coefficients.AsReadOnlySpan();
        var weights = new double[coefficients.Length];
        if (contrast is null)
        {
            weights[row] = 1;
        }
        else
        {
            contrast.RowSpan(row).CopyTo(weights);
        }

        // A contrast adds up rounded coefficients, and their rounding stays when large terms cancel.
        var rounding = 0.0;
        for (var j = 0; j < weights.Length; j++)
        {
            rounding += Math.Abs(weights[j] * coefficients[j]) * RegressionFit.UnitRoundoff;
        }

        // The solver leaves another error in the coefficients of a Gaussian fit if its columns nearly repeat each other.
        var remainder = 0.0;
        if (fit is GaussianFit { Remainder: > 0 } gaussian)
        {
            var factor = new double[weights.Length];
            _ = gaussian.EstimateRow(weights, factor);
            remainder = gaussian.Remainder * RobustInference.Length(factor);
        }

        // An interval cannot be finer than the spacing of doubles near its estimate. If the model fits almost exactly, that
        // is all the width it has. So count only an error that is larger than the spacing. Terms that cancel must also lose
        // two digits.
        var spacing = RegressionFit.UnitRoundoff * Math.Abs(interval.Estimate);
        var error = (rounding * RegressionFit.LargestMovement > spacing ? rounding : 0) + (remainder > spacing ? remainder : 0);
        if (error > RegressionFit.LargestMovement * interval.StandardError)
        {
            throw new InvalidOperationException($"Rounding could change the interval of '{label}', because the fit adds up " +
                "terms that are far larger than its standard error. " + RegressionFit.OriginAdvice + RegressionFit.RepeatAdvice);
        }
    }

    private static PairsBootstrapReplicate Refit(RegressionSpec spec, ReadOnlySpan<int> indices, Contrast? contrast)
    {
        FitStatus? status = null;
        try
        {
            var fit = GeneralizedLinearModel.Fit(spec.SelectRows(indices));
            status = fit.Status;
            return new(status, fit.Value is RegressionFit refit ? Evaluate(refit, contrast) : null);
        }
        catch (ArithmeticException)
        {
            return new(status, null);
        }
    }
}
