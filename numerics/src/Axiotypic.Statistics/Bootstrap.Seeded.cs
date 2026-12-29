// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public static partial class Bootstrap
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the seed separates these overloads from the ones that take a generator. The lower priority
    // on the progress overloads keeps a positional default bound to the original parameter.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Draws bootstrap means from a seed, on one or more workers.</summary>
    /// <remarks>
    /// The number of workers does not change a result. Replicate i draws from
    /// <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsBootstrap, job: i)</c>, so the draws differ
    /// from those of a single generator with the same seed. A missing value makes a replicate NaN.
    /// </remarks>
    /// <param name="sample">The observations, which are copied once.</param>
    /// <param name="iterations">The number of replicates.</param>
    /// <param name="seed">The seed that replays the draws.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="cancellationToken">Stops the calculation between replicates.</param>
    /// <returns>The means in replicate order.</returns>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The iteration count is negative, or the number of workers is neither positive nor -1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static double[] Mean<T>(ReadOnlySpan<T> sample, int iterations, ulong seed,
        int maxDegreeOfParallelism, CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T> =>
            Mean(sample, null, iterations, seed, maxDegreeOfParallelism, cancellationToken);

    /// <inheritdoc cref="Mean{T}(ReadOnlySpan{T}, int, ulong, int, CancellationToken)"/>
    /// <exception cref="InvalidOperationException"><paramref name="progress"/> already belongs to a call.</exception>
    [OverloadResolutionPriority(-2)]
    public static double[] Mean<T>(ReadOnlySpan<T> sample, ResamplingProgress? progress,
        int iterations, ulong seed, int maxDegreeOfParallelism,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        ValidateSample(sample.Length, iterations);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Begin(iterations);
        if (iterations == 0)
        {
            return [];
        }

        var results = new double[iterations];
        var observations = sample.ToArray();
        ReplicateLoop.Run(iterations, maxDegreeOfParallelism, () => observations,
            (i, values) => results[i] = DrawMean(values, Stream(seed, i)), null, progress, cancellationToken);
        return results;
    }

    /// <inheritdoc cref="Mean{T}(ReadOnlySpan{T}, int, ulong, int, CancellationToken)"/>
    [OverloadResolutionPriority(-1)]
    public static double[] Mean<T>(ReadOnlyTensorSpan<T> sample, int iterations, ulong seed,
        int maxDegreeOfParallelism, CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T> =>
            Mean(sample, null, iterations, seed, maxDegreeOfParallelism, cancellationToken);

    /// <inheritdoc cref="Mean{T}(ReadOnlySpan{T},
    ///     ResamplingProgress, int, ulong, int, CancellationToken)"/>
    [OverloadResolutionPriority(-3)]
    public static double[] Mean<T>(ReadOnlyTensorSpan<T> sample, ResamplingProgress? progress,
        int iterations, ulong seed, int maxDegreeOfParallelism,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        if (SkipTensor(sample, iterations, progress))
        {
            return [];
        }

        using var values = new TensorSample<T>(sample);
        return Mean(values.Values, progress, iterations, seed, maxDegreeOfParallelism, cancellationToken);
    }

    /// <inheritdoc cref="Mean{T}(ReadOnlySpan{T}, int, ulong, int, CancellationToken)"/>
    public static double[] Mean<T>(IReadOnlySeries<T> sample, int iterations, ulong seed,
        int maxDegreeOfParallelism, CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T> =>
            Mean(sample, null, iterations, seed, maxDegreeOfParallelism, cancellationToken);

    /// <inheritdoc cref="Mean{T}(ReadOnlySpan{T},
    ///     ResamplingProgress, int, ulong, int, CancellationToken)"/>
    [OverloadResolutionPriority(-2)]
    public static double[] Mean<T>(IReadOnlySeries<T> sample, ResamplingProgress? progress,
        int iterations, ulong seed, int maxDegreeOfParallelism,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Mean(sample.AsReadOnlySpan(), progress, iterations, seed, maxDegreeOfParallelism, cancellationToken);
    }

    /// <summary>Evaluates a statistic on bootstrap samples drawn from a seed, on one or more workers.</summary>
    /// <remarks>
    /// The number of workers does not change a result. The samples are those of
    /// <see cref="Mean{T}(ReadOnlySpan{T}, int, ulong, int, CancellationToken)"/> for the same seed.
    /// With more than one worker, the statistic runs on several threads at the same time, so it must not
    /// change anything that the calls share. The return value is recorded even when nonfinite.
    /// If the statistic throws, the exception from the lowest-numbered replicate that failed propagates.
    /// Other workers may already have started later replicates.
    /// </remarks>
    /// <param name="sample">The observations, which are copied once.</param>
    /// <param name="statistic">The statistic. It receives as many observations as the sample has.</param>
    /// <param name="iterations">The number of replicates.</param>
    /// <param name="seed">The seed that replays the draws.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="cancellationToken">Stops the calculation between replicates.</param>
    /// <returns>The values of the statistic in replicate order.</returns>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The iteration count is negative, or the number of workers is neither positive nor -1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static double[] Replicates<T>(ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic,
        int iterations, ulong seed, int maxDegreeOfParallelism, CancellationToken cancellationToken = default) =>
            Replicates(sample, statistic, null, iterations, seed, maxDegreeOfParallelism, cancellationToken);

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, ulong, int, CancellationToken)"/>
    /// <exception cref="InvalidOperationException"><paramref name="progress"/> already belongs to a call.</exception>
    [OverloadResolutionPriority(-2)]
    public static double[] Replicates<T>(ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress, int iterations, ulong seed, int maxDegreeOfParallelism,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ValidateSample(sample.Length, iterations);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Begin(iterations);
        if (iterations == 0)
        {
            return [];
        }

        return Fill(sample.ToArray(), statistic, iterations, seed, maxDegreeOfParallelism, progress, cancellationToken);
    }

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, ulong, int, CancellationToken)"/>
    [OverloadResolutionPriority(-1)]
    public static double[] Replicates<T>(ReadOnlyTensorSpan<T> sample, Func<ReadOnlySpan<T>, double> statistic,
        int iterations, ulong seed, int maxDegreeOfParallelism, CancellationToken cancellationToken = default) =>
            Replicates(sample, statistic, null, iterations, seed, maxDegreeOfParallelism, cancellationToken);

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, CancellationToken)"/>
    [OverloadResolutionPriority(-3)]
    public static double[] Replicates<T>(ReadOnlyTensorSpan<T> sample, Func<ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress, int iterations, ulong seed, int maxDegreeOfParallelism,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(statistic);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        if (SkipTensor(sample, iterations, progress))
        {
            return [];
        }

        using var values = new TensorSample<T>(sample);
        return Replicates(values.Values, statistic, progress, iterations, seed, maxDegreeOfParallelism, cancellationToken);
    }

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, ulong, int, CancellationToken)"/>
    public static double[] Replicates<T>(IReadOnlySeries<T> sample, Func<ReadOnlySpan<T>, double> statistic,
        int iterations, ulong seed, int maxDegreeOfParallelism, CancellationToken cancellationToken = default)
        where T : IEquatable<T> =>
            Replicates(sample, statistic, null, iterations, seed, maxDegreeOfParallelism, cancellationToken);

    /// <inheritdoc cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, CancellationToken)"/>
    [OverloadResolutionPriority(-2)]
    public static double[] Replicates<T>(IReadOnlySeries<T> sample, Func<ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress, int iterations, ulong seed, int maxDegreeOfParallelism,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Replicates(sample.AsReadOnlySpan(), statistic, progress, iterations, seed,
            maxDegreeOfParallelism, cancellationToken);
    }

    /// <summary>
    /// Computes a confidence interval and a standard error from a seed, on one or more workers.
    /// </summary>
    /// <remarks>
    /// The number of workers does not change a result. The limits follow the rules of the overload that takes a
    /// generator, applied to the values that
    /// <see cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, ulong, int, CancellationToken)"/>
    /// returns for the same seed. The workers also share the delete-one estimates of BCa.
    /// With more than one worker, the statistic runs on several threads at the same time, so it must not
    /// change anything that the calls share.
    /// </remarks>
    /// <param name="sample">The observations, which are copied once.</param>
    /// <param name="statistic">The statistic. For BCa it must also accept a sample one element shorter.</param>
    /// <param name="iterations">The number of replicates, at least two.</param>
    /// <param name="seed">The seed that replays the draws.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="level">The confidence level, between 0 and 1.</param>
    /// <param name="method">How to find the limits.</param>
    /// <param name="alternative">Greater gives a lower bound and Less gives an upper bound.</param>
    /// <param name="cancellationToken">Stops the calculation between evaluations of the statistic.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="NumericsArgumentException">BCa needs at least two observations.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Fewer than two iterations, a level outside the open interval (0, 1), an unknown method or alternative, or
    /// a number of workers that is neither positive nor -1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static BootstrapResult ConfidenceInterval<T>(
        ReadOnlySpan<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default) =>
            ConfidenceInterval(sample, statistic, null, iterations, seed, maxDegreeOfParallelism,
                level, method, alternative, cancellationToken);

    /// <inheritdoc cref="ConfidenceInterval{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, ulong, int,
    ///     double, BootstrapIntervalMethod, AlternativeHypothesis, CancellationToken)"/>
    /// <exception cref="InvalidOperationException"><paramref name="progress"/> already belongs to a call.</exception>
    [OverloadResolutionPriority(-2)]
    public static BootstrapResult ConfidenceInterval<T>(
        ReadOnlySpan<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        ValidateInterval(sample.Length, iterations, level, method, alternative);

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Begin(iterations);
        var observations = sample.ToArray();
        var estimate = statistic(observations);
        cancellationToken.ThrowIfCancellationRequested();
        var values = Fill(observations, statistic, iterations, seed, maxDegreeOfParallelism, progress, cancellationToken);
        progress?.StartInterval();
        var bias = Bias(estimate, values, method);
        var acceleration = double.NaN;
        if (double.IsFinite(bias))
        {
            var omitted = new double[observations.Length];
            ReplicateLoop.Run(omitted.Length, maxDegreeOfParallelism, () => new T[observations.Length - 1],
                (i, reduced) =>
                {
                    observations.AsSpan(0, i).CopyTo(reduced);
                    observations.AsSpan(i + 1).CopyTo(reduced.AsSpan(i));
                    omitted[i] = statistic(reduced);
                }, null, progress: null, cancellationToken);
            acceleration = Acceleration(omitted);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var result = Summarize(estimate, values, level, method, alternative, bias, acceleration);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <inheritdoc cref="ConfidenceInterval{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, ulong, int,
    ///     double, BootstrapIntervalMethod, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-1)]
    public static BootstrapResult ConfidenceInterval<T>(
        ReadOnlyTensorSpan<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default) =>
            ConfidenceInterval(sample, statistic, null, iterations, seed, maxDegreeOfParallelism,
                level, method, alternative, cancellationToken);

    /// <inheritdoc cref="ConfidenceInterval{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, double, BootstrapIntervalMethod, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-3)]
    public static BootstrapResult ConfidenceInterval<T>(
        ReadOnlyTensorSpan<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(statistic);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        ValidateInterval(TensorViews.VectorLength(sample), iterations, level, method, alternative);
        using var values = new TensorSample<T>(sample);
        return ConfidenceInterval(values.Values, statistic, progress, iterations, seed, maxDegreeOfParallelism,
            level, method, alternative, cancellationToken);
    }

    /// <inheritdoc cref="ConfidenceInterval{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, ulong, int,
    ///     double, BootstrapIntervalMethod, AlternativeHypothesis, CancellationToken)"/>
    public static BootstrapResult ConfidenceInterval<T>(
        IReadOnlySeries<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T> =>
            ConfidenceInterval(sample, statistic, null, iterations, seed, maxDegreeOfParallelism,
                level, method, alternative, cancellationToken);

    /// <inheritdoc cref="ConfidenceInterval{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, double, BootstrapIntervalMethod, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-2)]
    public static BootstrapResult ConfidenceInterval<T>(
        IReadOnlySeries<T> sample,
        Func<ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return ConfidenceInterval(sample.AsReadOnlySpan(), statistic, progress, iterations, seed, maxDegreeOfParallelism,
            level, method, alternative, cancellationToken);
    }

#pragma warning restore RS0026

    private static double[] Fill<T>(T[] sample, Func<ReadOnlySpan<T>, double> statistic, int iterations, ulong seed,
        int maxDegreeOfParallelism, ResamplingProgress? progress, CancellationToken cancellationToken)
    {
        var values = new double[iterations];
        ReplicateLoop.Run(iterations, maxDegreeOfParallelism, () => new T[sample.Length],
            (i, resample) =>
            {
                Draw(sample, resample, Stream(seed, i));
                values[i] = statistic(resample);
            }, null, progress, cancellationToken);
        return values;
    }

    private static Philox Stream(ulong seed, int replicate) =>
        PhiloxStreams.Create(seed, RandomStreamOperation.NumericsBootstrap, job: replicate);
}
