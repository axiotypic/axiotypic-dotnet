// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public static partial class Bootstrap
{
    /// <summary>Evaluates a statistic on samples made of blocks of neighboring values.</summary>
    /// <remarks>
    /// <para>Use this when nearby values depend on each other. Each block starts at a random value and runs for
    /// <paramref name="blockLength"/> values. After the last value it continues with the first, which is called a
    /// circular block bootstrap, so that every value is equally likely to be drawn. The last block is cut if the sample
    /// would be longer than the original.</para>
    /// <para>Each sample takes one draw for each block. With blocks of one value, the draws are those of
    /// <see cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, IRandomSource)"/>.</para>
    /// </remarks>
    /// <typeparam name="T">The type of a value.</typeparam>
    /// <param name="sample">The values in the order of their periods.</param>
    /// <param name="statistic">Receives each sample, and is called once for each.</param>
    /// <param name="periods">The period of each value.</param>
    /// <param name="blockLength">The number of values in a block. At least two whole blocks must fit in the sample.</param>
    /// <param name="iterations">The number of samples.</param>
    /// <param name="rng">The source of the random numbers.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentException">There is not one period for each value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The iteration count is negative, the block length is below 1, or two
    /// blocks do not fit.</exception>
    public static double[] BlockReplicates<T>(ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic,
        PeriodSequence periods, int blockLength, int iterations, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfNegative(iterations);
        EmptySequenceException.ThrowIfEmpty(sample);
        ValidateBlocks(sample.Length, periods, blockLength);
        if (iterations == 0)
        {
            return [];
        }

        var values = new double[iterations];
        var rows = new int[sample.Length];
        var resample = new T[sample.Length];
        foreach (ref var value in values.AsSpan())
        {
            DrawBlocks(rows, blockLength, rng);
            for (var i = 0; i < rows.Length; i++)
            {
                resample[i] = sample[rows[i]];
            }

            value = statistic(resample);
        }

        return values;
    }

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here a generator or a seed separates the two.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Computes a confidence interval for a statistic from samples made of blocks of neighboring values.</summary>
    /// <remarks>
    /// <para>The samples are those of
    /// <see cref="BlockReplicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, PeriodSequence, int, int, IRandomSource)"/>.
    /// The limits are quantiles of their statistics, as in the methods for single values. A nonfinite estimate or replicate
    /// gives NaN limits and standard error.</para>
    /// <para>Too few blocks, or blocks too short to preserve the dependence, can make the interval too narrow.</para>
    /// </remarks>
    /// <typeparam name="T">The type of a value.</typeparam>
    /// <param name="sample">The values in the order of their periods.</param>
    /// <param name="statistic">Receives the sample first and then each new one.</param>
    /// <param name="periods">The period of each value.</param>
    /// <param name="blockLength">The number of values in a block. At least two whole blocks must fit in the sample.</param>
    /// <param name="iterations">The number of samples, at least 2.</param>
    /// <param name="rng">The source of the random numbers.</param>
    /// <param name="level">The confidence level, between 0 and 1.</param>
    /// <param name="method">Percentile or basic. BCa is refused, because it leaves out single values.</param>
    /// <param name="alternative">Greater gives a lower bound and Less an upper bound.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentException">There is not one period for each value, or the method is BCa.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are fewer than two iterations, the level is not between 0 and 1,
    /// the block length is below 1, two blocks do not fit, or the method or the alternative is unknown.</exception>
    public static BootstrapResult BlockConfidenceInterval<T>(ReadOnlySpan<T> sample,
        Func<ReadOnlySpan<T>, double> statistic, PeriodSequence periods, int blockLength, int iterations,
        IRandomSource rng, double level = 0.95, BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 2);
        EmptySequenceException.ThrowIfEmpty(sample);
        ValidateBlocks(sample.Length, periods, blockLength);
        ValidateBlockInterval(level, method, alternative);
        var estimate = statistic(sample);
        var values = BlockReplicates(sample, statistic, periods, blockLength, iterations, rng);
        return SummarizeBlocks(estimate, values, level, method, alternative, blockLength);
    }

    /// <summary>Evaluates a statistic on samples of blocks drawn from a seed, on one or more workers.</summary>
    /// <remarks>
    /// <para>The number of workers does not change a result. The blocks follow the rules of the overload that takes a
    /// generator. Sample i draws from <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsBootstrap, job: i)</c>. With
    /// blocks of one value, the samples are those of
    /// <see cref="Replicates{T}(ReadOnlySpan{T}, Func{ReadOnlySpan{T}, double}, int, ulong, int, CancellationToken)"/>.</para>
    /// <para>With more than one worker, the statistic runs on several threads at the same time, so it must not change
    /// anything that the calls share. If it throws, the exception from the lowest-numbered sample that failed
    /// propagates.</para>
    /// </remarks>
    /// <typeparam name="T">The type of a value.</typeparam>
    /// <param name="sample">The values in the order of their periods, which are copied once.</param>
    /// <param name="statistic">Receives each sample, and is called once for each.</param>
    /// <param name="periods">The period of each value.</param>
    /// <param name="blockLength">The number of values in a block. At least two whole blocks must fit in the sample.</param>
    /// <param name="iterations">The number of samples.</param>
    /// <param name="seed">The seed that replays the draws.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="cancellationToken">Stops the calculation between samples.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentException">There is not one period for each value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The iteration count is negative, the block length is below 1, two blocks
    /// do not fit, or the number of workers is neither positive nor -1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static double[] BlockReplicates<T>(ReadOnlySpan<T> sample, Func<ReadOnlySpan<T>, double> statistic,
        PeriodSequence periods, int blockLength, int iterations, ulong seed, int maxDegreeOfParallelism,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentOutOfRangeException.ThrowIfNegative(iterations);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        EmptySequenceException.ThrowIfEmpty(sample);
        ValidateBlocks(sample.Length, periods, blockLength);
        cancellationToken.ThrowIfCancellationRequested();
        return iterations == 0
            ? []
            : FillBlocks(sample.ToArray(), statistic, blockLength, iterations, seed, maxDegreeOfParallelism, cancellationToken);
    }

    /// <summary>Computes a confidence interval from samples of blocks drawn from a seed, on one or more workers.</summary>
    /// <remarks>
    /// The number of workers does not change a result. The limits follow the rules of the overload that takes a generator. With
    /// more than one worker, the statistic runs on several threads at the same time, so it must not change anything that
    /// the calls share.
    /// </remarks>
    /// <typeparam name="T">The type of a value.</typeparam>
    /// <param name="sample">The values in the order of their periods, which are copied once.</param>
    /// <param name="statistic">Receives the sample first and then each new one.</param>
    /// <param name="periods">The period of each value.</param>
    /// <param name="blockLength">The number of values in a block. At least two whole blocks must fit in the sample.</param>
    /// <param name="iterations">The number of samples, at least 2.</param>
    /// <param name="seed">The seed that replays the draws.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="level">The confidence level, between 0 and 1.</param>
    /// <param name="method">Percentile or basic. BCa is refused, because it leaves out single values.</param>
    /// <param name="alternative">Greater gives a lower bound and Less an upper bound.</param>
    /// <param name="cancellationToken">Stops the calculation between samples.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentException">There is not one period for each value, or the method is BCa.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are fewer than two iterations, the level is not between 0 and 1,
    /// the block length is below 1, two blocks do not fit, the method or the alternative is unknown, or the number of workers
    /// is neither positive nor -1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static BootstrapResult BlockConfidenceInterval<T>(ReadOnlySpan<T> sample,
        Func<ReadOnlySpan<T>, double> statistic, PeriodSequence periods, int blockLength, int iterations, ulong seed,
        int maxDegreeOfParallelism, double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 2);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        EmptySequenceException.ThrowIfEmpty(sample);
        ValidateBlocks(sample.Length, periods, blockLength);
        ValidateBlockInterval(level, method, alternative);
        cancellationToken.ThrowIfCancellationRequested();
        var observations = sample.ToArray();
        var estimate = statistic(observations);
        cancellationToken.ThrowIfCancellationRequested();
        var values = FillBlocks(observations, statistic, blockLength, iterations, seed, maxDegreeOfParallelism, cancellationToken);
        var result = SummarizeBlocks(estimate, values, level, method, alternative, blockLength);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

#pragma warning restore RS0026

    // The block methods own their replicates, so Summarize can reorder them in place. ValidateBlockInterval rules out BCa.
    private static BootstrapResult SummarizeBlocks(double estimate, Span<double> values, double level,
        BootstrapIntervalMethod method, AlternativeHypothesis alternative, int blockLength) =>
        Summarize(estimate, values, level, method, alternative, double.NaN, double.NaN) with { BlockLength = blockLength };

    private static double[] FillBlocks<T>(T[] sample, Func<ReadOnlySpan<T>, double> statistic, int blockLength, int iterations,
        ulong seed, int maxDegreeOfParallelism, CancellationToken cancellationToken)
    {
        var values = new double[iterations];
        ReplicateLoop.Run(iterations, maxDegreeOfParallelism, () => Tuple.Create(new int[sample.Length], new T[sample.Length]),
            (i, worker) =>
            {
                var (rows, resample) = worker;
                DrawBlocks(rows, blockLength, Stream(seed, i), cancellationToken);
                for (var j = 0; j < rows.Length; j++)
                {
                    resample[j] = sample[rows[j]];
                }

                values[i] = statistic(resample);
            }, finish: null, progress: null, cancellationToken);
        return values;
    }

    /// <summary>Draws the rows of one sample of circular blocks.</summary>
    internal static void DrawBlocks(Span<int> rows, int blockLength, IRandomSource rng,
        CancellationToken cancellationToken = default)
    {
        var row = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            if (i % 256 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            row = i % blockLength == 0 ? rng.NextInt32(rows.Length) : row + 1 == rows.Length ? 0 : row + 1;
            rows[i] = row;
        }
    }

    internal static void ValidateBlocks(int rows, PeriodSequence periods, int blockLength)
    {
        if (periods.Count != rows)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"There are {periods.Count} periods for {rows} rows."), nameof(periods));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(blockLength, 1);
        if (blockLength > rows / 2)
        {
            // A single block holds almost every row, so all samples would have nearly the same statistic.
            throw new ArgumentOutOfRangeException(nameof(blockLength), blockLength, string.Create(
                CultureInfo.InvariantCulture, $"At least two whole blocks must fit in the {rows} rows."));
        }
    }

    internal static void ValidateBlockInterval(double level, BootstrapIntervalMethod method, AlternativeHypothesis alternative)
    {
        ValidateInterval(level, method, alternative);
        if (method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated)
        {
            throw new ArgumentException(
                "BCa leaves out single rows, which assumes that they are independent. Use Percentile or Basic with blocks.",
                nameof(method));
        }
    }
}
