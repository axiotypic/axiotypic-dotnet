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
    /// <typeparam name="T">The element type of both samples. Use <see cref="double"/>, <see cref="int"/>,
    /// <see cref="long"/> or <see cref="decimal"/>.</typeparam>
    /// <param name="x">The sample that keeps its order.</param>
    /// <param name="y">The sample to permute. The test shuffles a copy.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="rng">The generator to use when the budget cannot cover all orders.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <returns>The observed Pearson coefficient and its p-value. Both are NaN if either sample is constant or
    /// contains a nonfinite value. The test still makes the scheduled draws.</returns>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not a supported sample type.</exception>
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
        return RunPearson(x, y, iterations, alternative, ShouldReduceProducts<T>(x.Length, iterations), rng);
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
    /// <typeparam name="T">The element type of both samples. Use <see cref="double"/>, <see cref="int"/>,
    /// <see cref="long"/> or <see cref="decimal"/>.</typeparam>
    /// <param name="x">The sample that keeps its order.</param>
    /// <param name="y">The sample to permute.</param>
    /// <param name="iterations">The most permutations to evaluate.</param>
    /// <param name="seed">The seed that replays the draws.</param>
    /// <param name="maxDegreeOfParallelism">The most workers at once, or -1 for no limit.</param>
    /// <param name="alternative">The tail or tails to count.</param>
    /// <param name="cancellationToken">Stops the test between permutations.</param>
    /// <returns>The observed Pearson coefficient and its p-value. Both are NaN if either sample is constant or
    /// contains a nonfinite value. The test still makes the scheduled draws.</returns>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not a supported sample type.</exception>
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
        return RunPearson(x, y, iterations, alternative, ShouldReduceProducts<T>(x.Length, iterations), null,
            seed, maxDegreeOfParallelism, progress, cancellationToken);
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
        if (typeof(T) != typeof(double) && typeof(T) != typeof(int) && typeof(T) != typeof(long)
            && typeof(T) != typeof(decimal))
        {
            throw new NotSupportedException(
                $"PearsonPairings does not support {typeof(T).Name}. Supported types are double, int, long and decimal.");
        }

        ValidateSamples(xLength, yLength, iterations, alternative, paired: true);
        Stats.ValidatePairs(xLength, yLength);
    }

    // Doubles can skip both BigInteger arrays. Integers and decimals need them either way.
    // The resampling benchmarks measure when the extra setup pays for itself.
    internal static bool ShouldReduceProducts<T>(int length, int iterations)
    {
        var minimum = typeof(T) == typeof(double)
            ? (length >= 4_096 ? 128 : 64)
            : (typeof(T) == typeof(int) ? 16 : 8);
        return iterations >= minimum || PairingCount(length, iterations).HasValue;
    }

    // The benchmarks can run the same assignments with the original, unrestricted arithmetic.
    internal static PermutationTestResult RunPearson<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, int iterations,
        AlternativeHypothesis alternative, bool tryReduce, IRandomSource? rng, ulong seed = 0,
        int maxDegreeOfParallelism = 1, ResamplingProgress? progress = null, CancellationToken cancellationToken = default)
        where T : struct, INumberBase<T>
    {
        var correlation = Stats.PearsonCorrelation<T, T, double>(x, y);
        if (!double.IsFinite(correlation))
        {
            // Every order is undefined. Let Pairings make the usual draws and count progress.
            return Run(x, y, static (_, _) => double.NaN);
        }

        // Permuting y fixes both means and both sums of squared deviations. Only the sum of products changes.
        // Pairings compares the sign of that change with zero, so only equal sums tie.
        BigInteger[]? left = null;
        BigInteger[]? right = null;
        if (tryReduce && ReduceProducts(x, y, out left, out right) is { } reduced)
        {
            var original = SumProducts(reduced.X, reduced.Y);
            return Run<ulong>(reduced.X, reduced.Y, (a, b) => SumProducts(a, b).CompareTo(original));
        }

        if (typeof(T) == typeof(double))
        {
            var first = SpanViews.As<T, double>(x);
            var second = SpanViews.As<T, double>(y);
            var negativeObserved = ExactDotProduct.Compute(first, second);
            negativeObserved.Multiply(-1);
            return Run(first, second, (a, b) =>
            {
                var difference = ExactDotProduct.Compute(a, b);
                difference.Add(negativeObserved);
                return difference.Sign;
            });
        }

        // Convert once, before shuffling. Each sample can use its own unit because the product of the two
        // scales is positive and the same for every order. Even a single product can exceed the input type.
        left ??= WholeUnits(x);
        right ??= WholeUnits(y);
        var observed = SumProducts(left, right);
        return Run<BigInteger>(left, right, (a, b) => SumProducts(a, b).CompareTo(observed));

        PermutationTestResult Run<TValue>(ReadOnlySpan<TValue> a, ReadOnlySpan<TValue> b,
            Func<ReadOnlySpan<TValue>, ReadOnlySpan<TValue>, double> compare)
        {
            var result = rng is not null
                ? Pairings(a, b, compare, iterations, rng, alternative)
                : Pairings(a, b, compare, progress, iterations, seed, maxDegreeOfParallelism, alternative,
                    cancellationToken);
            return result with { Statistic = correlation };
        }
    }

    private static BigInteger[] WholeUnits<T>(ReadOnlySpan<T> sample)
        where T : struct, INumberBase<T>
    {
        var units = new ExactUnits<T>(sample);
        var counts = new BigInteger[sample.Length];
        for (var i = 0; i < counts.Length; i++)
        {
            counts[i] = units.Count(sample[i]);
        }

        return counts;
    }

    // Subtracting a constant from either sample adds the same constant to every sum of products.
    // Dividing all the differences by a common positive divisor preserves both order and equality.
    internal static (ulong[] X, ulong[] Y)? ReduceProducts<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y,
        out BigInteger[] left, out BigInteger[]? right)
        where T : struct, INumberBase<T>
    {
        // Keep the counts for the BigInteger fallback. Doubles can fall back without converting y.
        left = WholeUnits(x);
        var a = Scale(left);
        if (a.Range > ulong.MaxValue)
        {
            right = null;
            return null;
        }

        right = WholeUnits(y);
        var b = Scale(right);
        if (b.Range > ulong.MaxValue || a.Range * b.Range * x.Length > (BigInteger)UInt128.MaxValue)
        {
            return null;
        }

        return (Array.ConvertAll(left, value => (ulong)((value - a.Min) / a.Step)),
            Array.ConvertAll(right, value => (ulong)((value - b.Min) / b.Step)));

        static (BigInteger Min, BigInteger Step, BigInteger Range) Scale(BigInteger[] values)
        {
            var min = values[0];
            var max = min;
            var step = BigInteger.Zero;
            foreach (var value in values)
            {
                min = BigInteger.Min(min, value);
                max = BigInteger.Max(max, value);
                if (!step.IsOne)
                {
                    // A divisor of every difference from the first value also divides each difference from min.
                    step = BigInteger.GreatestCommonDivisor(step, value - values[0]);
                }
            }

            // A finite correlation rules out a constant sample.
            return (min, step, (max - min) / step);
        }
    }

    private static UInt128 SumProducts(ReadOnlySpan<ulong> x, ReadOnlySpan<ulong> y)
    {
        // All terms are nonnegative. The bound in ReduceProducts covers every partial sum in every order.
        UInt128 sum = 0;
        for (var i = 0; i < x.Length; i++)
        {
            sum += Math.BigMul(x[i], y[i]);
        }

        return sum;
    }

    private static BigInteger SumProducts(ReadOnlySpan<BigInteger> x, ReadOnlySpan<BigInteger> y)
    {
        var sum = BigInteger.Zero;
        for (var i = 0; i < x.Length; i++)
        {
            sum += x[i] * y[i];
        }

        return sum;
    }
}
