// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public static partial class PermutationTest
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the seed separates these overloads from the ones that take a generator. The lower priority
    // on the progress overloads keeps a positional default bound to the original parameter.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests exchangeability between two independent samples from a seed, on one or more workers.</summary>
    /// <remarks>
    /// The number of workers does not change a result. Permutation i draws from
    /// <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: i)</c>, so a randomized
    /// p-value can differ from that of a single generator with the same seed. An exact test gives the same result
    /// as the overload that takes a generator. With more than one worker, the statistic runs on several threads
    /// at the same time, so it must not change anything that the calls share.
    /// The statistic must be invariant to the order within each group.
    /// </remarks>
    /// <param name="x">The first sample, which is copied.</param>
    /// <param name="y">The second sample, which is copied.</param>
    /// <param name="statistic">The statistic of the two groups.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="seed">The seed that replays the draws. Exact enumeration makes none.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="cancellationToken">Stops the test between permutations.</param>
    /// <exception cref="EmptySequenceException">Either sample is empty.</exception>
    /// <exception cref="OverflowException">The two samples together have more than <see cref="int.MaxValue"/>
    /// observations.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The iteration count is not positive, the alternative is unknown, or the number of workers is neither
    /// positive nor -1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static PermutationTestResult TwoSample<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default) =>
            TwoSample(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    /// <exception cref="InvalidOperationException"><paramref name="progress"/> already belongs to a call.</exception>
    [OverloadResolutionPriority(-2)]
    public static PermutationTestResult TwoSample<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
    {
        Validate(x.Length, y.Length, statistic, iterations, alternative, paired: false);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();

        var size = x.Length;
        var pooled = new T[checked(x.Length + y.Length)];
        x.CopyTo(pooled);
        y.CopyTo(pooled.AsSpan(size));
        var partitions = PartitionCount(pooled.Length, Math.Min(x.Length, y.Length), iterations);
        progress?.Begin(partitions ?? iterations);
        return Evaluate<T>(statistic(x, y), partitions, iterations, (pooled.Length, 0),
            (i, values, _) =>
            {
                var first = values.AsSpan(0, size);
                var second = values.AsSpan(size);
                if (partitions is { } count)
                {
                    CopyPartition(pooled, i, count, first, second);
                }
                else
                {
                    pooled.CopyTo(values, 0);
                    Stream(seed, i).Shuffle(values.AsSpan());
                }

                return statistic(first, second);
            }, alternative, maxDegreeOfParallelism, progress, cancellationToken);
    }

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult TwoSample<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default) =>
            TwoSample(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-3)]
    public static PermutationTestResult TwoSample<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Validate(TensorViews.VectorLength(x), TensorViews.VectorLength(y), statistic, iterations, alternative,
            paired: false);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return TwoSample(first.Values, second.Values, statistic, progress, iterations, seed,
            maxDegreeOfParallelism, alternative, cancellationToken);
    }

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    public static PermutationTestResult TwoSample<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T> =>
            TwoSample(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-2)]
    public static PermutationTestResult TwoSample<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return TwoSample(x.AsReadOnlySpan(), y.AsReadOnlySpan(), statistic, progress, iterations, seed,
            maxDegreeOfParallelism, alternative, cancellationToken);
    }

    /// <summary>Tests exchangeability within each pair of observations from a seed, on one or more workers.</summary>
    /// <remarks>
    /// The number of workers does not change a result. Permutation i draws from
    /// <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: i)</c>, so a randomized
    /// p-value can differ from that of a single generator with the same seed. An exact test gives the same result
    /// as the overload that takes a generator. With more than one worker, the statistic runs on several threads
    /// at the same time, so it must not change anything that the calls share.
    /// </remarks>
    /// <param name="x">The first observation of each pair. The values are copied.</param>
    /// <param name="y">The second observation of each pair. The values are copied.</param>
    /// <param name="statistic">The statistic of the two samples.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="seed">The seed that replays the draws. Exact enumeration makes none.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="cancellationToken">Stops the test between permutations.</param>
    /// <exception cref="NumericsArgumentException">The samples differ in length or are empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The iteration count is not positive, the alternative is unknown, or the number of workers is neither
    /// positive nor -1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static PermutationTestResult Paired<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default) =>
            Paired(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    /// <exception cref="InvalidOperationException"><paramref name="progress"/> already belongs to a call.</exception>
    [OverloadResolutionPriority(-2)]
    public static PermutationTestResult Paired<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
    {
        Validate(x.Length, y.Length, statistic, iterations, alternative, paired: true);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();

        var a = x.ToArray();
        var b = y.ToArray();
        var assignments = SwapCount(a.Length, iterations);
        progress?.Begin(assignments ?? iterations);
        return Evaluate<T>(statistic(a, b), assignments, iterations, (a.Length, a.Length),
            (i, first, second) =>
            {
                var rng = assignments.HasValue ? null : Stream(seed, i);
                for (var j = 0; j < a.Length; j++)
                {
                    // Shuffling two elements in NumPy swaps them when the low bit is zero.
                    var swap = rng is null ? (i & (1 << j)) != 0 : (rng.NextUInt32() & 1) == 0;
                    (first[j], second[j]) = swap ? (b[j], a[j]) : (a[j], b[j]);
                }

                return statistic(first, second);
            }, alternative, maxDegreeOfParallelism, progress, cancellationToken);
    }

    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult Paired<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default) =>
            Paired(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-3)]
    public static PermutationTestResult Paired<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Validate(TensorViews.VectorLength(x), TensorViews.VectorLength(y), statistic, iterations, alternative,
            paired: true);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return Paired(first.Values, second.Values, statistic, progress, iterations, seed,
            maxDegreeOfParallelism, alternative, cancellationToken);
    }

    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    public static PermutationTestResult Paired<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T> =>
            Paired(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-2)]
    public static PermutationTestResult Paired<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Paired(x.AsReadOnlySpan(), y.AsReadOnlySpan(), statistic, progress, iterations, seed,
            maxDegreeOfParallelism, alternative, cancellationToken);
    }

    /// <summary>Tests an association by permuting y relative to a fixed x, from a seed, on one or more workers.</summary>
    /// <remarks>
    /// The number of workers does not change a result. Permutation i draws from
    /// <c>PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: i)</c>, so a randomized
    /// p-value can differ from that of a single generator with the same seed. An exact test gives the same result
    /// as the overload that takes a generator. With more than one worker, the statistic runs on several threads
    /// at the same time, so it must not change anything that the calls share.
    /// </remarks>
    /// <param name="x">The sample that keeps its order. The values are copied.</param>
    /// <param name="y">The sample to permute. The values are copied.</param>
    /// <param name="statistic">A statistic of the pairs, such as a correlation.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="seed">The seed that replays the draws. Exact enumeration makes none.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="cancellationToken">Stops the test between permutations.</param>
    /// <exception cref="NumericsArgumentException">The samples differ in length or are empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The iteration count is not positive, the alternative is unknown, or the number of workers is neither
    /// positive nor -1.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static PermutationTestResult Pairings<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default) =>
            Pairings(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="Pairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    /// <exception cref="InvalidOperationException"><paramref name="progress"/> already belongs to a call.</exception>
    [OverloadResolutionPriority(-2)]
    public static PermutationTestResult Pairings<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
    {
        Validate(x.Length, y.Length, statistic, iterations, alternative, paired: true);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();

        var a = x.ToArray();
        var b = y.ToArray();
        var pairings = PairingCount(b.Length, iterations);
        progress?.Begin(pairings ?? iterations);
        return Evaluate<T>(statistic(a, b), pairings, iterations, (b.Length, 0),
            (i, shuffled, _) =>
            {
                b.CopyTo(shuffled, 0);
                if (pairings is { } count)
                {
                    Arrange<T>(shuffled, i, count);
                }
                else
                {
                    Stream(seed, i).Shuffle(shuffled.AsSpan());
                }

                return statistic(a, shuffled);
            }, alternative, maxDegreeOfParallelism, progress, cancellationToken);
    }

    /// <inheritdoc cref="Pairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult Pairings<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default) =>
            Pairings(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="Pairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-3)]
    public static PermutationTestResult Pairings<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Validate(TensorViews.VectorLength(x), TensorViews.VectorLength(y), statistic, iterations, alternative,
            paired: true);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return Pairings(first.Values, second.Values, statistic, progress, iterations, seed,
            maxDegreeOfParallelism, alternative, cancellationToken);
    }

    /// <inheritdoc cref="Pairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int,
    ///     ulong, int, AlternativeHypothesis, CancellationToken)"/>
    public static PermutationTestResult Pairings<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T> =>
            Pairings(x, y, statistic, null, iterations, seed, maxDegreeOfParallelism,
                alternative, cancellationToken);

    /// <inheritdoc cref="Pairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     ResamplingProgress, int, ulong, int, AlternativeHypothesis, CancellationToken)"/>
    [OverloadResolutionPriority(-2)]
    public static PermutationTestResult Pairings<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Pairings(x.AsReadOnlySpan(), y.AsReadOnlySpan(), statistic, progress, iterations, seed,
            maxDegreeOfParallelism, alternative, cancellationToken);
    }

#pragma warning restore RS0026

    // Counts the statistic of each assignment. A worker reuses two arrays of the given lengths.
    private static PermutationTestResult Evaluate<T>(double observed, int? assignments, int iterations,
        (int First, int Second) lengths, Func<int, T[], T[], double> evaluate, AlternativeHypothesis alternative,
        int maxDegreeOfParallelism, ResamplingProgress? progress, CancellationToken cancellationToken)
    {
        var counts = new TailCounts(observed);
        var gate = new Lock();
        ReplicateLoop.Run(assignments ?? iterations, maxDegreeOfParallelism, () => new Worker<T>(lengths, observed),
            (i, worker) => worker.Counts.Add(evaluate(i, worker.First, worker.Second)),
            worker =>
            {
                lock (gate)
                {
                    counts.Add(worker.Counts);
                }
            }, progress, cancellationToken);
        return counts.Result(assignments.HasValue, alternative);
    }

    // Copies the partition with a given rank in the order of NextPartition.
    private static void CopyPartition<T>(ReadOnlySpan<T> pooled, int rank, int count, Span<T> first, Span<T> second)
    {
        var selected = 0;
        for (var i = 0; i < pooled.Length; i++)
        {
            // Of the partitions still possible, those with this observation in the first group come first.
            var with = (int)((long)count * (first.Length - selected) / (pooled.Length - i));
            if (rank < with)
            {
                first[selected++] = pooled[i];
                count = with;
            }
            else
            {
                second[i - selected] = pooled[i];
                rank -= with;
                count -= with;
            }
        }
    }

    // Reorders the values to the pairing with a given rank in the order of NextPairing.
    private static void Arrange<T>(Span<T> values, int rank, int count)
    {
        for (var i = 0; i < values.Length; i++)
        {
            // Each remaining value leads an equal share of the pairings still possible.
            count /= values.Length - i;
            var next = i + (rank / count);
            rank %= count;
            var value = values[next];
            values[i..next].CopyTo(values[(i + 1)..]);
            values[i] = value;
        }
    }

    private static Philox Stream(ulong seed, int permutation) =>
        PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: permutation);

    private sealed class Worker<T>((int First, int Second) lengths, double observed)
    {
        public readonly T[] First = new T[lengths.First];
        public readonly T[] Second = new T[lengths.Second];
        public TailCounts Counts = new(observed);
    }
}
