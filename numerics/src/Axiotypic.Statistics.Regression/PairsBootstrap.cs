// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Content;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Marginal confidence intervals from resampling independent observation rows with replacement.</summary>
/// <remarks>
/// Each sample draws as many rows as the original data. A row can appear several times or be left out.
/// The response, predictors, offset and trial count travel together. The spread of the refitted estimates
/// measures sampling uncertainty. Each interval covers one coefficient or contrast separately.
/// </remarks>
public sealed class PairsBootstrap : IContentSource
{
    /// <summary>Shows the estimates, bootstrap errors and limits, with warnings for failed refits.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ResamplingContent.Describe(this, options);
    }

    /// <summary>Writes the results in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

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
    /// <summary>Gets the controls and ordered bootstrap and delete-one outcomes when recorded.</summary>
    public BootstrapRefits? Refits { get; private init; }
    /// <summary>Gets the resampling streams. Delete-one fits use none.</summary>
    public PhiloxStreamRange Streams => new(Seed, RandomStreamOperation.RegressionPairsBootstrap, Replicates.Count);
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
    /// <para>
    /// The default percentile interval uses quantiles of the bootstrap estimates. For 95% coverage it
    /// uses the 2.5th and 97.5th percentiles. The basic interval reflects the percentile limits around the
    /// observed estimate. The bias-corrected and accelerated (BCa) method adjusts the quantiles using the
    /// bootstrap distribution and refits that omit one observation at a time.
    /// </para>
    /// Keeps training transformations and levels fixed. Use only with independent sampling units. Use
    /// <see cref="BlockBootstrap"/> if nearby rows depend on each other.
    /// Cancellation applies to both resampled and delete-one fits. The method waits for the workers to stop before it throws.
    /// A failed bootstrap replicate gives NaN limits and standard errors. A failed delete-one refit
    /// invalidates the BCa limits. See section 3.5 of
    /// <see href="https://doi.org/10.22004/ag.econ.273466">MacKinnon (2006)</see> for the resampling,
    /// section 5.4 of <see href="https://doi.org/10.48550/arXiv.1411.5279">Hesterberg (2014)</see> for the basic interval, and
    /// sections 2 and 3 of <see href="https://doi.org/10.1080/10618600.2020.1714633">Efron and Narasimhan (2020)</see> for the
    /// percentile and BCa intervals.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The fit was loaded from a file, or rounding could change an interval by more
    /// than 0.01 standard errors.</exception>
    /// <param name="fit">A fixed-effects fit with its independent training rows.</param>
    /// <param name="replicates">Number of samples to draw, at least two.</param>
    /// <param name="seed">Seed for reproducing the row draws.</param>
    /// <param name="contrast">Rows of weights on coefficients, or null for the coefficients themselves.</param>
    /// <param name="level">Coverage for each interval, strictly between zero and one.</param>
    /// <param name="method">How to turn bootstrap estimates into interval limits.</param>
    /// <param name="alternative">Whether to report both limits or a one-sided bound.</param>
    /// <param name="maxDegreeOfParallelism">Worker limit, or −1 for the default.</param>
    /// <param name="cancellationToken">Cancels the calculation without returning partial intervals.</param>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
    /// <example>
    /// An intercept-only Gaussian fit estimates the mean. Each refit is the mean of seven sampled waits.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var y = Series.Create([1d, 2, 3, 4, 5, 6, 7], name: "wait");
    /// var fit = GeneralizedLinearModel.FitGaussian(Gaussian(y).On(Intercept)).GetFitOrThrow();
    /// var result = PairsBootstrap.ConfidenceIntervals(fit, replicates: 999, seed: 17);
    /// if (result.Failed == 0)
    /// {
    ///     var interval = result.Intervals[0];
    ///     System.Console.WriteLine($"{interval.Estimate} with limits {interval.Lower} and {interval.Upper}");
    /// }
    /// </code>
    /// </example>
    public static PairsBootstrap ConfidenceIntervals(RegressionFit fit, int replicates, ulong seed,
        Contrast? contrast = null, double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default) =>
        ConfidenceIntervalsCore(fit, replicates, seed, contrast, level, method, alternative, maxDegreeOfParallelism,
            null, cancellationToken);

    /// <summary>Records the controls and outcomes of all resampled and BCa delete-one fits.</summary>
    /// <remarks>
    /// See <see cref="ConfidenceIntervals"/> for the sampling procedure. Read <see cref="Refits"/> to
    /// diagnose failures. A direct Gaussian fit uses <see cref="RefitPolicy.LibraryDefaults"/>. For count
    /// models, supply replacement options only with <see cref="RefitPolicy.Explicit"/>.
    /// </remarks>
    /// <exception cref="OperationCanceledException">The caller canceled the run. No partial records are returned.</exception>
    public static PairsBootstrap ConfidenceIntervalsRecorded(RegressionFit fit, int replicates, ulong seed,
        RefitPolicy policy, CountFitOptions? options = null, Contrast? contrast = null, double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        cancellationToken.ThrowIfCancellationRequested();
        var deleted = method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated ? fit.ObservationCount : 0;
        return ConfidenceIntervalsCore(fit, replicates, seed, contrast, level, method, alternative, maxDegreeOfParallelism,
            BootstrapRefits.Resolve(fit, policy, options, replicates, deleted), cancellationToken);
    }

    internal static PairsBootstrap ConfidenceIntervalsCore(RegressionFit fit, int replicates, ulong seed,
        Contrast? contrast, double level, BootstrapIntervalMethod method, AlternativeHypothesis alternative,
        int maxDegreeOfParallelism, BootstrapRefits? capture, CancellationToken cancellationToken,
        Action<FitTrial>? trialStarted = null)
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

        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();
        // A fit without its training rows fails here, before any sampling.
        var spec = fit.Specification;
        var restore = fit is GaussianFit { KeepsOffsets: true };
        var n = fit.ObservationCount;
        var bca = method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated;
        if (bca && n < 2)
        {
            throw new ArgumentException("BCa requires at least two observations.", nameof(fit));
        }

        var estimates = Evaluate(fit.Coefficients, contrast);
        var cancellation = new FitCancellation(cancellationToken, trialStarted);
        var original = GetDifferences(fit, spec, contrast, restore, estimates, cancellation);
        var labels = contrast?.Labels ?? fit.Schema.Columns.Select(c => c.DisplayName).ToImmutableArray();
        var samples = new PairsBootstrapReplicate[replicates];
        var jackknife = new PairsBootstrapReplicate[bca ? n : 0];
        var sampleDifferences = new Differences?[samples.Length];
        var jackknifeDifferences = new Differences?[jackknife.Length];
        ReplicateLoop.Run(samples.Length, maxDegreeOfParallelism, () => new int[n], (i, indices) =>
        {
            // PAIR occupies a separate Philox seed domain from parametric bootstrap and Bayesian sampling.
            var rng = PhiloxStreams.Create(seed, RandomStreamOperation.RegressionPairsBootstrap, job: i);
            for (var j = 0; j < n; j++)
            {
                cancellation.CheckRow(j);
                indices[j] = rng.NextInt32(n);
            }

            (samples[i], sampleDifferences[i]) = Refit(spec, indices, contrast, restore, estimates, capture, i, cancellation);
        }, finish: null, progress: null, cancellationToken);

        ReplicateLoop.Run(jackknife.Length, maxDegreeOfParallelism, () => new int[n - 1], (omitted, indices) =>
        {
            for (var j = 0; j < indices.Length; j++)
            {
                cancellation.CheckRow(j);
                indices[j] = j < omitted ? j : j + 1;
            }

            (jackknife[omitted], jackknifeDifferences[omitted]) =
                Refit(spec, indices, contrast, restore, estimates, capture, omitted, cancellation, deleteOne: true);
        }, finish: null, progress: null, cancellationToken);

        var intervals = GetIntervals(fit, contrast, labels, estimates, original, samples, sampleDifferences, jackknife,
            jackknifeDifferences, level, method, alternative, cancellation);
        cancellation.Check();
        return new PairsBootstrap(seed, labels, intervals, samples, jackknife) { Refits = capture };
    }

    /// <summary>Finds the intervals, and refuses one that rounding could change. The delete-one refits are empty unless the
    /// method is BCa.</summary>
    internal static BootstrapResult[] GetIntervals(RegressionFit fit, Contrast? contrast, IReadOnlyList<string> labels,
        double[] estimates, Differences original, PairsBootstrapReplicate[] samples, Differences?[] sampleDifferences,
        PairsBootstrapReplicate[] jackknife, Differences?[] jackknifeDifferences, double level,
        BootstrapIntervalMethod method, AlternativeHypothesis alternative, FitCancellation cancellation)
    {
        var bca = method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated;
        var intervals = new BootstrapResult[estimates.Length];
        var column = new double[samples.Length];
        var deleted = new double[jackknife.Length];
        var differences = new double[samples.Length];
        var deletedDifferences = new double[jackknife.Length];
        var sizes = bca && fit is GaussianFit gaussian ? gaussian.GetRoundedSizes() : null;
        var kept = new double[samples.Length];
        var keptDeleted = new double[jackknife.Length];
        for (var j = 0; j < estimates.Length; j++)
        {
            cancellation.Check();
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
            var estimate = original.Values[j];
            var rounding = Math.Max(original.Errors[j], Math.Max(CopyColumn(sampleDifferences, j, differences),
                CopyColumn(jackknifeDifferences, j, deletedDifferences)));
            var error = Stats.StandardDeviation(differences);
            var weights = new double[fit.Rank];
            if (contrast is null)
            {
                weights[j] = 1;
            }
            else
            {
                contrast.RowSpan(j).CopyTo(weights);
            }

            var allowance = GetAllowance(rounding, error, fit, weights, origin);
            if (!(rounding <= Math.Max(RegressionFit.LargestMovement * error, allowance)))
            {
                throw CreateRoundingException(labels[j]);
            }

            // BCa counts the replicates below the estimate, so rounding must not take one to the other side. It must not separate
            // estimates that are equal either. So a replicate that hardly moved keeps its value here.
            if (!bca || !HaveCrossed(column, sampleDifferences, original, j, origin,
                sizes is null ? 0 : 8 * ((GaussianFit)fit).GetRoundingNoise(weights, sizes)))
            {
                double[] keptEstimate = [estimate];
                differences.CopyTo(kept);
                deletedDifferences.CopyTo(keptDeleted);
                var moved = HaveMoved(keptEstimate, [origin], origin, error, allowance) |
                    HaveMoved(kept, column, origin, error, allowance) |
                    HaveMoved(keptDeleted, deleted, origin, bca ? Stats.StandardDeviation(deletedDifferences) : 0,
                        allowance);
                if (!moved || IsNear(intervals[j], Bootstrap.ConfidenceIntervalFromReplicates(keptEstimate[0], kept, level,
                    method, alternative, keptDeleted), origin, allowance))
                {
                    continue;
                }
            }

            var accurate = Bootstrap.ConfidenceIntervalFromReplicates(estimate, differences, level, method, alternative,
                deletedDifferences);

            // Rounding could have put a replicate that is very near to the estimate on either side of it. Try both, unless the
            // standard error itself is only rounding. A limit does not show a change that is less than the step between doubles.
            if (bca && rounding <= RegressionFit.LargestMovement * error)
            {
                var spacing = Math.BitIncrement(Math.Abs(origin)) - Math.Abs(origin);
                foreach (var side in new[] { Math.BitDecrement(estimate), Math.BitIncrement(estimate) })
                {
                    for (var i = 0; i < column.Length; i++)
                    {
                        column[i] = differences[i] != estimate && GetSide(sampleDifferences[i]!, original, j) == 0
                            ? side : differences[i];
                    }

                    var other = Bootstrap.ConfidenceIntervalFromReplicates(estimate, column, level, method, alternative,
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

        return intervals;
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

    internal static double[] Evaluate(CoefficientVector coefficients, Contrast? contrast) =>
        contrast is null ? coefficients.AsReadOnlySpan().ToArray() : contrast.Evaluate(coefficients);

    internal static Differences GetDifferences(RegressionFit fit, RegressionSpec spec, Contrast? contrast, bool restore,
        double[] origins, FitCancellation cancellation)
    {
        // If the columns nearly depend on each other, a fit can need the correction although one number for each coefficient has
        // enough digits.
        if (fit is GaussianFit { IsCorrected: false } gaussian && !(gaussian.LimitEstimateError().Error <= GaussianFit.SmallError) &&
            GeneralizedLinearModel.FitCore(spec, correct: true, restore, allowed: 0, checkColumns: false,
                cancellation: cancellation).Value is RegressionFit corrected)
        {
            fit = corrected;
        }

        var errors = new double[origins.Length];
        return new(fit.EstimateDifferences(contrast, origins, errors), errors);
    }

    // Finds whether rounding took a replicate to the other side of the estimate. Decimal responses have rounding of their own,
    // which separates samples whose decimals have the same mean. That does not count.
    private static bool HaveCrossed(ReadOnlySpan<double> estimates, Differences?[] samples, Differences original, int row,
        double origin, double noise)
    {
        for (var i = 0; i < estimates.Length; i++)
        {
            var side = GetSide(samples[i]!, original, row, noise);
            if (side != 0 && side != Math.Sign(estimates[i] - origin))
            {
                return true;
            }
        }

        return false;
    }

    // Returns -1 if a replicate is below the estimate and 1 if it is above. Returns 0 if rounding could be all that separates
    // them.
    private static int GetSide(Differences sample, Differences original, int row, double noise = 0)
    {
        var distance = sample.Values[row] - original.Values[row];
        return Math.Abs(distance) > sample.Errors[row] + original.Errors[row] + noise ? Math.Sign(distance) : 0;
    }

    // A failed refit gives NaN, which stays.
    private static bool HaveMoved(Span<double> differences, ReadOnlySpan<double> estimates, double origin, double error,
        double allowance)
    {
        var moved = false;
        for (var i = 0; i < differences.Length; i++)
        {
            var reported = estimates[i] - origin;
            if (Math.Abs(differences[i] - reported) > SmallestMovement * error + allowance)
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
        new($"Rounding could change the interval of '{MessageText.Describe(label)}', because the fit adds up terms that are far " +
            "larger than its standard error. " + RegressionFit.OriginAdvice + RegressionFit.RepeatAdvice);

    // Returns how much rounding can change an interval that has no width of its own.
    private static double GetAllowance(double rounding, double error, RegressionFit fit, ReadOnlySpan<double> weights,
        double estimate)
    {
        // If the model fits almost exactly, the responses have no noise except their own rounding. Then this allows what a change
        // of a few last digits in every response could do.
        var lastDigits = 4 * RegressionFit.UnitRoundoff * Math.Abs(estimate);
        var noise = fit.GetRoundingNoise(weights);
        var allowance = 8 * Math.Sqrt(fit.ObservationCount) * noise + lastDigits;
        if (error <= noise && rounding <= allowance)
        {
            return allowance;
        }

        // Every refit can have the same estimate, such as the mean of a constant response. The spread that is left contains the
        // rounding errors, so they are as small, unless the terms of the estimate cancel. Then their last digits can hide more.
        var size = 0.0;
        for (var i = 0; i < weights.Length; i++)
        {
            size += Math.Abs(weights[i] * fit.Coefficients[i]);
        }

        return error <= Math.Min(rounding, lastDigits) && size <= 4 * Math.Abs(estimate) ? Math.Max(rounding, lastDigits) : 0;
    }

    // The accurate interval is one of differences from the origin.
    private static bool IsNear(BootstrapResult reported, BootstrapResult accurate, double origin, double allowance = 0)
    {
        return IsClose(reported.Estimate - origin, accurate.Estimate) && IsClose(reported.StandardError, accurate.StandardError) &&
            IsClose(reported.Lower - origin, accurate.Lower) && IsClose(reported.Upper - origin, accurate.Upper);

        // Limits can be infinite or NaN.
        bool IsClose(double a, double b) =>
            a.Equals(b) || Math.Abs(a - b) <= RegressionFit.LargestMovement * accurate.StandardError + allowance;
    }

    internal static (PairsBootstrapReplicate Replicate, Differences? Differences) Refit(RegressionSpec spec,
        ReadOnlySpan<int> indices, Contrast? contrast, bool restore, double[] origins,
        BootstrapRefits? capture, int index, FitCancellation cancellation, bool deleteOne = false)
    {
        FitStatus? status = null;
        try
        {
            // If the fit to all the rows keeps the digits that the offsets take from the response, these do too.
            cancellation.Check();
            var rows = spec.SelectRows(indices);
            var fit = BootstrapRefits.Fit(rows, true, restore, capture, index, cancellation, deleteOne);
            status = fit.Status;
            if (fit.Value is not RegressionFit refit)
            {
                return (new(status, null), null);
            }

            // The replicate comes from one number for each coefficient, and the difference from two.
            var first = refit is GaussianFit gaussian ? gaussian.GetFirstCoefficients() : refit.Coefficients;
            return (new(status, Evaluate(first, contrast)), GetDifferences(refit, rows, contrast, restore, origins, cancellation));
        }
        catch (ArithmeticException)
        {
            return (new(status, null), null);
        }
    }

    // How far each estimate is from the reported one, and the most that rounding could have changed that.
    internal sealed record Differences(double[] Values, double[] Errors);
}
