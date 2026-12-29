// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public static partial class PermutationTest
{
    // As in Pairings, the generator and seed distinguish the calls. Lower priorities keep arrays bound to spans
    // and a positional default bound to the overload without progress.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests Pearson correlation by permuting the positions of y relative to a fixed x.</summary>
    /// <remarks>
    /// Pair observations by position. Under the null hypothesis, all orders of y must be equally likely.
    /// Equal values at different positions count separately. The test compares sums of products exactly for the
    /// supplied values, even when two correlations round to the same number. This applies to both sampled and
    /// exhaustive tests. <see cref="PermutationTestResult.IsExact"/> says whether the test visited every order.
    /// </remarks>
    /// <typeparam name="T">The element type of both samples. Only <see cref="double"/> is supported.</typeparam>
    /// <param name="x">The sample that keeps its order.</param>
    /// <param name="y">The sample to permute. The test shuffles a copy.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="rng">The generator to use when the budget cannot cover all orders.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <returns>The observed Pearson coefficient and its p-value. Both are NaN if either sample is constant or
    /// contains a nonfinite value. The test still makes the scheduled draws.</returns>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not <see cref="double"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    /// <exception cref="EmptySequenceException">Either sample is empty.</exception>
    /// <exception cref="NumericsArgumentException">The samples differ in length or have fewer than two pairs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The budget is not positive or the alternative is unknown.</exception>
    public static PermutationTestResult PearsonPairings<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(rng);
        ValidatePearson<T>(x.Length, y.Length, iterations, alternative);
        var compare = PearsonOrder(x, y, out var correlation);
        return Pairings(x, y, compare, iterations, rng, alternative) with { Statistic = correlation };
    }

    /// <inheritdoc cref="PearsonPairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, int, IRandomSource, AlternativeHypothesis)"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult PearsonPairings<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(rng);
        ValidatePearson<T>(TensorViews.VectorLength(x), TensorViews.VectorLength(y), iterations, alternative);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return PearsonPairings(first.Values, second.Values, iterations, rng, alternative);
    }

    /// <inheritdoc cref="PearsonPairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, int, IRandomSource, AlternativeHypothesis)"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static PermutationTestResult PearsonPairings<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return PearsonPairings(x.AsReadOnlySpan(), y.AsReadOnlySpan(), iterations, rng, alternative);
    }

    /// <summary>Tests Pearson correlation by permuting y relative to a fixed x from a seed.</summary>
    /// <remarks>
    /// The test copies both samples. It compares sums of products exactly for the supplied values.
    /// Each sampled permutation has its own random stream, so the number of workers cannot change the result.
    /// The draws can differ from those of a single generator with the same seed. Full enumeration makes no draws.
    /// </remarks>
    /// <typeparam name="T">The element type of both samples. Only <see cref="double"/> is supported.</typeparam>
    /// <param name="x">The sample that keeps its order.</param>
    /// <param name="y">The sample to permute.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="seed">The seed that replays the draws.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="cancellationToken">Stops the test between permutations.</param>
    /// <returns>The observed Pearson coefficient and its p-value. Both are NaN if either sample is constant or
    /// contains a nonfinite value. The test still makes the scheduled draws.</returns>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not <see cref="double"/>.</exception>
    /// <exception cref="EmptySequenceException">Either sample is empty.</exception>
    /// <exception cref="NumericsArgumentException">The samples differ in length or have fewer than two pairs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The budget is not positive, the alternative is unknown or
    /// the worker count is neither positive nor -1.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static PermutationTestResult PearsonPairings<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T> =>
            PearsonPairings(x, y, null, iterations, seed, maxDegreeOfParallelism, alternative, cancellationToken);

    /// <inheritdoc cref="PearsonPairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, int, ulong, int, AlternativeHypothesis,
    ///     CancellationToken)"/>
    /// <exception cref="InvalidOperationException"><paramref name="progress"/> already belongs to a call.</exception>
    [OverloadResolutionPriority(-2)]
    public static PermutationTestResult PearsonPairings<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        ValidatePearson<T>(x.Length, y.Length, iterations, alternative);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();
        var compare = PearsonOrder(x, y, out var correlation);
        var result = Pairings(x, y, compare, progress, iterations, seed, maxDegreeOfParallelism, alternative,
            cancellationToken);
        return result with { Statistic = correlation };
    }

    /// <inheritdoc cref="PearsonPairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, int, ulong, int, AlternativeHypothesis,
    ///     CancellationToken)"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult PearsonPairings<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T> =>
            PearsonPairings(x, y, null, iterations, seed, maxDegreeOfParallelism, alternative, cancellationToken);

    /// <inheritdoc cref="PearsonPairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, ResamplingProgress, int, ulong, int,
    ///     AlternativeHypothesis, CancellationToken)"/>
    /// <exception cref="NumericsArgumentException">Either tensor has rank other than one.</exception>
    [OverloadResolutionPriority(-3)]
    public static PermutationTestResult PearsonPairings<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePearson<T>(TensorViews.VectorLength(x), TensorViews.VectorLength(y), iterations, alternative);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return PearsonPairings(first.Values, second.Values, progress, iterations, seed, maxDegreeOfParallelism,
            alternative, cancellationToken);
    }

    /// <inheritdoc cref="PearsonPairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, int, ulong, int, AlternativeHypothesis,
    ///     CancellationToken)"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static PermutationTestResult PearsonPairings<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T> =>
            PearsonPairings(x, y, null, iterations, seed, maxDegreeOfParallelism, alternative, cancellationToken);

    /// <inheritdoc cref="PearsonPairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, ResamplingProgress, int, ulong, int,
    ///     AlternativeHypothesis, CancellationToken)"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    [OverloadResolutionPriority(-2)]
    public static PermutationTestResult PearsonPairings<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        ResamplingProgress? progress,
        int iterations,
        ulong seed,
        int maxDegreeOfParallelism,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return PearsonPairings(x.AsReadOnlySpan(), y.AsReadOnlySpan(), progress, iterations, seed,
            maxDegreeOfParallelism, alternative, cancellationToken);
    }

#pragma warning restore RS0026

    private static void ValidatePearson<T>(int xLength, int yLength, int iterations, AlternativeHypothesis alternative)
    {
        if (typeof(T) != typeof(double))
        {
            throw new NotSupportedException($"PearsonPairings does not support {typeof(T).Name}. Use double.");
        }

        ValidateSamples(xLength, yLength, iterations, alternative, paired: true);
        Stats.ValidatePairs(xLength, yLength);
    }

    private static Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> PearsonOrder<T>(
        ReadOnlySpan<T> x, ReadOnlySpan<T> y, out double correlation)
        where T : struct, INumberBase<T>
    {
        correlation = Stats.PearsonCorrelation<T, T, double>(x, y);
        if (!double.IsFinite(correlation))
        {
            // Every order is undefined. Let Pairings make the usual draws and count progress.
            return static (_, _) => double.NaN;
        }

        // Permuting y fixes both means and both sums of squared deviations. Only the sum of products changes.
        // Return its change as -1, 0 or 1. Pairings compares these with zero, so only equal sums tie.
        var negativeObserved = Products(x, y);
        negativeObserved.Multiply(-1);
        return (a, b) =>
        {
            var difference = Products(a, b);
            difference.Add(negativeObserved);
            return difference.Sign;
        };

        // ValidatePearson has checked that T is double. Neither span needs a copy.
        static ExactProductSum Products(ReadOnlySpan<T> a, ReadOnlySpan<T> b) =>
            ExactDotProduct.Compute(SpanViews.As<T, double>(a), SpanViews.As<T, double>(b));
    }
}
