// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public static partial class PermutationTest
{
    // These calls need names of their own. As overloads of TwoSample, Paired and Pairings, they would stop F# from
    // choosing the overload for a progress monitor that is null or has no stated type. As there, the type of the
    // samples and the seed separate the overloads, and the lower priority keeps arrays bound to spans.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests whether observations are exchangeable between two independent samples, and counts a score in
    /// place of the statistic.</summary>
    /// <remarks>
    /// <para>
    /// The test reassigns the observations to groups of the original sizes, as <c>TwoSample</c> does. The score must
    /// not depend on the order within each group.
    /// </para>
    /// <para>
    /// The test compares each score with the score of the original samples. Only scores that compare as equal tie, with
    /// no allowance for rounding. A two-sided test doubles the smaller tail, so it needs an order and no absolute value.
    /// </para>
    /// <para>
    /// The order must be consistent. The test compares the scores in both directions and stops if the answers
    /// contradict each other. It cannot detect an order that is consistent and wrong. The test keeps the score of the
    /// original samples, so return a value that does not change later.
    /// </para>
    /// </remarks>
    /// <param name="x">The first sample. The test rearranges a copy.</param>
    /// <param name="y">The second sample. The test rearranges a copy.</param>
    /// <param name="statistic">The estimate to show in <see cref="PermutationTestResult.Statistic"/>. The test calls
    /// it once, for the original samples. The value does not affect the p-value, even if it is nonfinite.</param>
    /// <param name="score"><inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"
    ///     path="/param[@name='score']/node()"/></param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="rng">The generator to use when the budget cannot cover all assignments.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="comparer">The order of the scores, or null for the order that <typeparamref name="TScore"/>
    /// defines.</param>
    /// <inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"
    ///     path="/*[self::typeparam or self::returns or self::exception[not(contains(@cref, 'NumericsArgumentException'))]]"/>
    /// <exception cref="EmptySequenceException">Either sample is empty.</exception>
    /// <exception cref="OverflowException">The two samples together have more than <see cref="int.MaxValue"/>
    /// observations.</exception>
    public static PermutationTestResult TwoSampleBy<T, TScore>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = TwoSample(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="TwoSampleBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult TwoSampleBy<T, TScore>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = TwoSample(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="TwoSampleBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static PermutationTestResult TwoSampleBy<T, TScore>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
        where T : IEquatable<T>
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = TwoSample(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <summary>Tests exchangeability between two independent samples from a seed, on one or more workers, and counts a
    /// score in place of the statistic.</summary>
    /// <remarks>
    /// <para>
    /// The test reassigns the observations to groups of the original sizes. It draws the same permutations as the
    /// seeded <c>TwoSample</c>, and the number of workers does not change a result. The score must not depend on the
    /// order within each group. With more than one worker, the score and the comparer run on several threads at the
    /// same time, so they must not change anything that the calls share.
    /// </para>
    /// <para>
    /// The test compares each score with the score of the original samples. Only scores that compare as equal tie, with
    /// no allowance for rounding. A two-sided test doubles the smaller tail, so it needs an order and no absolute value.
    /// </para>
    /// <para>
    /// The order must be consistent. The test compares the scores in both directions and stops if the answers
    /// contradict each other. It cannot detect an order that is consistent and wrong. The test keeps the score of the
    /// original samples, so return a value that does not change later.
    /// </para>
    /// </remarks>
    /// <param name="x">The first sample. The test rearranges a copy.</param>
    /// <param name="y">The second sample. The test rearranges a copy.</param>
    /// <param name="statistic">The estimate to show in <see cref="PermutationTestResult.Statistic"/>. The test calls
    /// it once, for the original samples. The value does not affect the p-value, even if it is nonfinite.</param>
    /// <param name="score"><inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"
    ///     path="/param[@name='score']/node()"/></param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="seed">The seed that replays the draws. Exact enumeration makes none.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="comparer">The order of the scores, or null for the order that <typeparamref name="TScore"/>
    /// defines.</param>
    /// <param name="progress">Counts the permutations that finish, or null. Pass a fresh monitor to each call.</param>
    /// <param name="cancellationToken">Stops the test between permutations.</param>
    /// <inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"
    ///     path="/*[self::typeparam or self::returns or self::exception[not(contains(@cref, 'NumericsArgumentException'))]]"/>
    /// <exception cref="EmptySequenceException">Either sample is empty.</exception>
    /// <exception cref="OverflowException">The two samples together have more than <see cref="int.MaxValue"/>
    /// observations.</exception>
    public static PermutationTestResult TwoSampleBy<T, TScore>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = TwoSample(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="TwoSampleBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult TwoSampleBy<T, TScore>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = TwoSample(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="TwoSampleBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static PermutationTestResult TwoSampleBy<T, TScore>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T>
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = TwoSample(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

    /// <summary>Tests whether labels are exchangeable within each pair of observations, and counts a score in place of
    /// the statistic.</summary>
    /// <remarks>
    /// <para>
    /// Observations at the same position form a pair. The test swaps the labels within each pair independently, as
    /// <c>Paired</c> does.
    /// </para>
    /// <para>
    /// The test compares each score with the score of the original samples. Only scores that compare as equal tie, with
    /// no allowance for rounding. A two-sided test doubles the smaller tail, so it needs an order and no absolute value.
    /// </para>
    /// <para>
    /// The order must be consistent. The test compares the scores in both directions and stops if the answers
    /// contradict each other. It cannot detect an order that is consistent and wrong. The test keeps the score of the
    /// original samples, so return a value that does not change later.
    /// </para>
    /// </remarks>
    /// <param name="x">The first observation of each pair. The test rearranges a copy.</param>
    /// <param name="y">The second observation of each pair. The test rearranges a copy.</param>
    /// <param name="statistic">The estimate to show in <see cref="PermutationTestResult.Statistic"/>. The test calls
    /// it once, for the original samples. The value does not affect the p-value, even if it is nonfinite.</param>
    /// <param name="score"><inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"
    ///     path="/param[@name='score']/node()"/></param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="rng">The generator to use when the budget cannot cover all assignments.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="comparer">The order of the scores, or null for the order that <typeparamref name="TScore"/>
    /// defines.</param>
    /// <inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"
    ///     path="/*[self::typeparam or self::returns or self::exception[not(contains(@cref, 'NumericsArgumentException'))]]"/>
    /// <exception cref="NumericsArgumentException">The samples differ in length or are empty.</exception>
    public static PermutationTestResult PairedBy<T, TScore>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Paired(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="PairedBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult PairedBy<T, TScore>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Paired(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="PairedBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static PermutationTestResult PairedBy<T, TScore>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
        where T : IEquatable<T>
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Paired(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <summary>Tests exchangeability within each pair of observations from a seed, on one or more workers, and counts a
    /// score in place of the statistic.</summary>
    /// <remarks>
    /// <para>
    /// Observations at the same position form a pair, and the test swaps the labels within each pair independently. It
    /// draws the same permutations as the seeded <c>Paired</c>, and the number of workers does not change a result.
    /// With more than one worker, the score and the comparer run on several threads at the same time, so they must not
    /// change anything that the calls share.
    /// </para>
    /// <para>
    /// The test compares each score with the score of the original samples. Only scores that compare as equal tie, with
    /// no allowance for rounding. A two-sided test doubles the smaller tail, so it needs an order and no absolute value.
    /// </para>
    /// <para>
    /// The order must be consistent. The test compares the scores in both directions and stops if the answers
    /// contradict each other. It cannot detect an order that is consistent and wrong. The test keeps the score of the
    /// original samples, so return a value that does not change later.
    /// </para>
    /// </remarks>
    /// <param name="x">The first observation of each pair. The test rearranges a copy.</param>
    /// <param name="y">The second observation of each pair. The test rearranges a copy.</param>
    /// <param name="statistic">The estimate to show in <see cref="PermutationTestResult.Statistic"/>. The test calls
    /// it once, for the original samples. The value does not affect the p-value, even if it is nonfinite.</param>
    /// <param name="score"><inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"
    ///     path="/param[@name='score']/node()"/></param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="seed">The seed that replays the draws. Exact enumeration makes none.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="comparer">The order of the scores, or null for the order that <typeparamref name="TScore"/>
    /// defines.</param>
    /// <param name="progress">Counts the permutations that finish, or null. Pass a fresh monitor to each call.</param>
    /// <param name="cancellationToken">Stops the test between permutations.</param>
    /// <inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"
    ///     path="/*[self::typeparam or self::returns or self::exception[not(contains(@cref, 'NumericsArgumentException'))]]"/>
    /// <exception cref="NumericsArgumentException">The samples differ in length or are empty.</exception>
    public static PermutationTestResult PairedBy<T, TScore>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Paired(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="PairedBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult PairedBy<T, TScore>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Paired(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="PairedBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static PermutationTestResult PairedBy<T, TScore>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T>
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Paired(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

    /// <summary>Tests an association by permuting y relative to a fixed x, and counts a score in place of the
    /// statistic.</summary>
    /// <remarks>
    /// <para>
    /// Use a score when different results can round to the same <see cref="double"/>, or equal results to different
    /// ones. The score can have any type with an order. The test compares each score with the score of the original
    /// pairs. Only scores that compare as equal tie, with no allowance for rounding. A two-sided test doubles the
    /// smaller tail, so it needs an order and no absolute value.
    /// </para>
    /// <para>
    /// The order must be consistent. The test compares the scores in both directions and stops if the answers
    /// contradict each other. It cannot detect an order that is consistent and wrong. The test keeps the score of the
    /// original pairs, so return a value that does not change later.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The element type of both samples.</typeparam>
    /// <typeparam name="TScore">The type that the test compares, such as <see cref="long"/> or
    /// <see cref="System.Numerics.BigInteger"/>.</typeparam>
    /// <param name="x">The sample that keeps its order.</param>
    /// <param name="y">The sample to permute. The test shuffles a copy.</param>
    /// <param name="statistic">The estimate to show in <see cref="PermutationTestResult.Statistic"/>. The test calls
    /// it once, for the original samples. The value does not affect the p-value, even if it is nonfinite.</param>
    /// <param name="score">The value to count. The test calls it for the original samples and for each permutation.
    /// A score is undefined if it is null, a missing value such as <see cref="NaInt{T}.Na"/>, or a NaN or infinite
    /// floating-point or complex number. For <see cref="NaFloat{T}"/> and <see cref="Complex{T}"/>, the test recognizes
    /// infinity, and NaN in a complex number, only if they hold <see cref="double"/>, <see cref="float"/> or
    /// <see cref="Half"/>. It does not look inside a tuple or any other type. For those, return a nullable score and use
    /// null for an undefined one.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="rng">The generator to use when the budget cannot cover all orders.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="comparer">The order of the scores, or null for the order that <typeparamref name="TScore"/>
    /// defines.</param>
    /// <returns>The estimate for the original samples and the p-value of their score. The p-value is NaN if any score
    /// is undefined, as <paramref name="score"/> describes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="statistic"/>, <paramref name="score"/> or
    /// <paramref name="rng"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="comparer"/> is null and <typeparamref name="TScore"/>
    /// defines no order.</exception>
    /// <exception cref="InvalidOperationException">The order contradicts itself: a score differs from itself, or
    /// swapping two scores does not reverse their order.</exception>
    /// <exception cref="NumericsArgumentException">The samples differ in length or are empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The iteration count is not positive or the alternative is
    /// unknown.</exception>
    public static PermutationTestResult PairingsBy<T, TScore>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Pairings(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult PairingsBy<T, TScore>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Pairings(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, IRandomSource, AlternativeHypothesis, IComparer{TScore})"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static PermutationTestResult PairingsBy<T, TScore>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null)
        where T : IEquatable<T>
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Pairings(x, y, order.Compare, iterations, rng, alternative);
        return result with { Statistic = order.Statistic };
    }

    /// <summary>Tests an association from a seed, on one or more workers, and counts a score in place of the
    /// statistic.</summary>
    /// <remarks>
    /// <para>
    /// The test permutes y relative to a fixed x. It draws the same permutations as the seeded call without a score,
    /// and the number of workers does not change a result. With more than one worker, the score and the comparer run on
    /// several threads at the same time, so they must not change anything that the calls share.
    /// </para>
    /// <para>
    /// Only scores that compare as equal tie, with no allowance for rounding. The order must be consistent. The test
    /// compares the scores in both directions and stops if the answers contradict each other. It keeps the score of
    /// the original pairs, so return a value that does not change later.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The element type of both samples.</typeparam>
    /// <typeparam name="TScore">The type that the test compares, such as <see cref="long"/> or
    /// <see cref="System.Numerics.BigInteger"/>.</typeparam>
    /// <param name="x">The sample that keeps its order.</param>
    /// <param name="y">The sample to permute. The test shuffles a copy.</param>
    /// <param name="statistic">The estimate to show in <see cref="PermutationTestResult.Statistic"/>. The test calls
    /// it once, for the original samples. The value does not affect the p-value, even if it is nonfinite.</param>
    /// <param name="score">The value to count. The test calls it for the original samples and for each permutation.
    /// A score is undefined if it is null, a missing value such as <see cref="NaInt{T}.Na"/>, or a NaN or infinite
    /// floating-point or complex number. For <see cref="NaFloat{T}"/> and <see cref="Complex{T}"/>, the test recognizes
    /// infinity, and NaN in a complex number, only if they hold <see cref="double"/>, <see cref="float"/> or
    /// <see cref="Half"/>. It does not look inside a tuple or any other type. For those, return a nullable score and use
    /// null for an undefined one.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="seed">The seed that replays the draws. Exact enumeration makes none.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="comparer">The order of the scores, or null for the order that <typeparamref name="TScore"/>
    /// defines.</param>
    /// <param name="progress">Counts the permutations that finish, or null. Pass a fresh monitor to each call.</param>
    /// <param name="cancellationToken">Stops the test between permutations.</param>
    /// <returns>The estimate for the original samples and the p-value of their score. The p-value is NaN if any score
    /// is undefined, as <paramref name="score"/> describes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="statistic"/> or <paramref name="score"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="comparer"/> is null and <typeparamref name="TScore"/>
    /// defines no order.</exception>
    /// <exception cref="InvalidOperationException">The order contradicts itself: a score differs from itself, or
    /// swapping two scores does not reverse their order. Also if
    /// <paramref name="progress"/> already belongs to a call.</exception>
    /// <exception cref="NumericsArgumentException">The samples differ in length or are empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The iteration count is not positive, the alternative is
    /// unknown, or the number of workers is neither positive nor -1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static PermutationTestResult PairingsBy<T, TScore>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Pairings(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult PairingsBy<T, TScore>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Pairings(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

    /// <inheritdoc cref="PairingsBy{T, TScore}(ReadOnlySpan{T}, ReadOnlySpan{T}, Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, TScore}, int, ulong, int, AlternativeHypothesis, IComparer{TScore},
    ///     ResamplingProgress, CancellationToken)"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static PermutationTestResult PairingsBy<T, TScore>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        IComparer<TScore>? comparer = null,
        ResamplingProgress? progress = null,
        CancellationToken cancellationToken = default)
        where T : IEquatable<T>
    {
        var order = new ScoreOrder<T, TScore>(statistic, score, comparer);
        var result = Pairings(x, y, order.Compare, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
        return result with { Statistic = order.Statistic };
    }

#pragma warning restore RS0026

    // Turns each score into the sign of its comparison with the original score. The observed sign is zero, and the
    // tolerances of TailCounts scale with the observed value, so only a sign of zero counts as a tie.
    private sealed class ScoreOrder<T, TScore>
    {
        private readonly Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> _statistic;
        private readonly Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> _score;
        private readonly IComparer<TScore> _comparer;
        private TScore _observed = default!;
        private bool _hasObserved;
        private bool _isDefined;

        public ScoreOrder(Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
            Func<ReadOnlySpan<T>, ReadOnlySpan<T>, TScore> score, IComparer<TScore>? comparer)
        {
            ArgumentNullException.ThrowIfNull(statistic);
            ArgumentNullException.ThrowIfNull(score);
            _statistic = statistic;
            _score = score;
            _comparer = comparer ?? Comparer<TScore>.Default;
        }

        public double Statistic { get; private set; }

        // Every test evaluates the original samples first, on the calling thread and before any worker starts.
        public double Compare(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        {
            var score = _score(x, y);
            if (!_hasObserved)
            {
                _observed = score;
                _isDefined = IsDefined(score);
                _hasObserved = true;
                Statistic = _statistic(x, y);
            }

            // A nonfinite value gives a NaN p-value without skipping draws. A comparer could order NaN or null.
            if (!_isDefined || !IsDefined(score))
            {
                return double.NaN;
            }

            // The original score comes through here too, so a comparer that never returns zero fails at once.
            var order = Math.Sign(_comparer.Compare(score, _observed));
            if (order != -Math.Sign(_comparer.Compare(_observed, score)))
            {
                throw new InvalidOperationException(
                    "The order of the scores contradicts itself. Swapping two scores must reverse their order.");
            }

            return order;
        }

        // Keep this list in step with the documentation of the overloads. The JIT and AOT compilers remove the cases
        // that cannot match TScore. A generic call to INumberBase.IsFinite would need reflection.
        private static bool IsDefined(TScore score) => score switch
        {
            null => false,
            double value => double.IsFinite(value),
            float value => float.IsFinite(value),
            Half value => Half.IsFinite(value),
            BFloat16 value => BFloat16.IsFinite(value),
            NFloat value => NFloat.IsFinite(value),
            Decimal32 value => Decimal32.IsFinite(value),
            Decimal64 value => Decimal64.IsFinite(value),
            Decimal128 value => Decimal128.IsFinite(value),
            Complex value => Complex.IsFinite(value),
            Complex<double> value => IsFinite(value),
            Complex<float> value => IsFinite(value),
            Complex<Half> value => IsFinite(value),
            NaFloat<double> value => IsFinite(value),
            NaFloat<float> value => IsFinite(value),
            NaFloat<Half> value => IsFinite(value),
            INaValue value => value.HasValue,
            _ => true,
        };

        // Some types implement IsFinite explicitly.
        private static bool IsFinite<TNumber>(TNumber value)
            where TNumber : INumberBase<TNumber> => TNumber.IsFinite(value);
    }
}
