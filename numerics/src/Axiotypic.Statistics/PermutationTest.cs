// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>Tests statistics by exchanging labels or permuting the pairings of two samples.</summary>
/// <remarks>
/// <para>
/// The null hypothesis must make the allowed rearrangements equally likely. This property is called
/// exchangeability. Compare the observed statistic with the statistics from rearranged data to see how often a
/// result at least as extreme would arise by chance.
/// </para>
/// <para>
/// Use <c>TwoSample</c> to reassign observations between groups, <c>Paired</c> to swap labels within matched
/// pairs, and <c>Pairings</c> to break the association between two variables by shuffling one of them.
/// For Pearson correlation, <c>PearsonPairings</c> compares the sums of products exactly.
/// </para>
/// When the number of label assignments fits the iteration budget, the test counts them all without
/// consuming random words. Otherwise it samples assignments independently and adds one to both the
/// tail count and the denominator. Ties count in both tails. A two-sided test doubles the smaller
/// tail probability, capped at one. A nonfinite statistic gives a NaN p-value without skipping draws.
/// Use a deterministic statistic that leaves observations unchanged. Permutations reuse temporary storage.
/// Exceptions from the statistic propagate to the caller.
/// <para>
/// For a callback, differences up to about 2e-14 times the absolute observed statistic count as ties.
/// Unless both statistics are whole numbers, so do differences up to 1e-10 times the smaller of that absolute
/// value and the range of all the statistics. This allows for the rounding of decimals such as 1000.2. The test
/// stores each difference that needs the final range to decide the tie.
/// </para>
/// <para>
/// The test can still miss ties if the observed statistic is zero apart from rounding, and the p-value is then too
/// small. Round the statistic in the callback, or test integers, such as tenths instead of decimals. The same can
/// happen for a difference of very large numbers, such as 6.022e23, because a <see cref="double"/> of that size is
/// always a whole number. Use a larger unit for them.
/// </para>
/// <para>
/// If both samples have an extreme outlier, most pairings differ only slightly. A callback can count different
/// correlations as ties and give too large a p-value. Use <c>PearsonPairings</c> for Pearson correlation.
/// </para>
/// <para>
/// To count a value that a <see cref="double"/> cannot hold, such as a large whole number, pass a score as well as
/// the statistic to <c>TwoSampleBy</c>, <c>PairedBy</c> or <c>PairingsBy</c>. No tolerance applies to scores.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics;
///
/// double[] a = [1, 2];
/// double[] b = [3, 4];
/// var test = PermutationTest.TwoSample&lt;double&gt;(
///     a, b, (x, y) =&gt; x.Mean() - y.Mean(),
///     iterations: 100, seed: 42, maxDegreeOfParallelism: 1);
/// bool exact = test.IsExact; // true
/// double p = test.PValue;    // 2/6 ≈ 0.333
/// </code>
/// There are six ways to choose the two observations in the first group. Only the original grouping and its
/// reverse give an absolute difference as large as 2. The budget covers every grouping.
/// </example>
public static partial class PermutationTest
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the samples separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests whether observations are exchangeable between two independent samples.</summary>
    /// <remarks>
    /// The statistic must be invariant to the order within each group. Exact enumeration considers
    /// each partition of the pooled observations into groups of the original sizes once. Randomized
    /// tests shuffle a fresh copy of the pooled observations at every iteration.
    /// </remarks>
    /// <exception cref="EmptySequenceException">Either sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The iteration count is not positive or the alternative is unknown.
    /// </exception>
    /// <exception cref="OverflowException">The two samples together have more than <see cref="int.MaxValue"/>
    /// observations.</exception>
    public static PermutationTestResult TwoSample<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        Validate(x.Length, y.Length, statistic, iterations, rng, alternative, paired: false);

        var length = checked(x.Length + y.Length);
        var counts = new TailCounts(statistic(x, y));
        using var buffer = new PooledBuffer<T>(length);
        var pooled = buffer.Values;
        var first = pooled[..x.Length];
        var second = pooled[x.Length..];

        var exact = PartitionCount(length, Math.Min(x.Length, y.Length), iterations).HasValue;
        if (exact)
        {
            // Select positions for the first group, leaving the complement for the second.
            using var selection = new PooledBuffer<int>(x.Length);
            var positions = selection.Values;
            for (var i = 0; i < positions.Length; i++)
            {
                positions[i] = i;
            }

            do
            {
                var selected = 0;
                for (var i = 0; i < length; i++)
                {
                    var value = i < x.Length ? x[i] : y[i - x.Length];
                    if (selected < positions.Length && i == positions[selected])
                    {
                        first[selected++] = value;
                    }
                    else
                    {
                        second[i - selected] = value;
                    }
                }

                counts.Add(statistic(first, second));
            }
            while (NextPartition(positions, length));
        }
        else
        {
            for (var i = 0; i < iterations; i++)
            {
                x.CopyTo(first);
                y.CopyTo(second);
                rng.Shuffle(pooled);
                counts.Add(statistic(first, second));
            }
        }

        return counts.Result(exact, alternative);
    }

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int, IRandomSource, AlternativeHypothesis)"/>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult TwoSample<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        Validate(TensorViews.VectorLength(x), TensorViews.VectorLength(y), statistic, iterations, rng, alternative,
            paired: false);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return TwoSample(first.Values, second.Values, statistic, iterations, rng, alternative);
    }

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int, IRandomSource, AlternativeHypothesis)"/>
    public static PermutationTestResult TwoSample<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return TwoSample(x.AsReadOnlySpan(), y.AsReadOnlySpan(), statistic, iterations, rng, alternative);
    }

    /// <summary>Tests whether labels are exchangeable within each pair of observations.</summary>
    /// <remarks>
    /// Observations at the same position form a pair. Each pair can swap labels independently,
    /// giving two to the power of the sample length possible assignments.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The samples differ in length or are empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The iteration count is not positive or the alternative is unknown.
    /// </exception>
    public static PermutationTestResult Paired<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        Validate(x.Length, y.Length, statistic, iterations, rng, alternative, paired: true);

        var assignments = SwapCount(x.Length, iterations);
        var exact = assignments.HasValue;
        var permutations = assignments ?? iterations;
        var counts = new TailCounts(statistic(x, y));
        using var first = new PooledBuffer<T>(x.Length);
        using var second = new PooledBuffer<T>(y.Length);
        var a = first.Values;
        var b = second.Values;
        for (var i = 0; i < permutations; i++)
        {
            for (var j = 0; j < x.Length; j++)
            {
                // Shuffling two elements in NumPy swaps them when the low bit is zero.
                var swap = exact ? (i & (1 << j)) != 0 : (rng.NextUInt32() & 1) == 0;
                (a[j], b[j]) = swap ? (y[j], x[j]) : (x[j], y[j]);
            }

            counts.Add(statistic(a, b));
        }

        return counts.Result(exact, alternative);
    }

    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int, IRandomSource, AlternativeHypothesis)"/>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult Paired<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        Validate(TensorViews.VectorLength(x), TensorViews.VectorLength(y), statistic, iterations, rng, alternative,
            paired: true);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return Paired(first.Values, second.Values, statistic, iterations, rng, alternative);
    }

    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int, IRandomSource, AlternativeHypothesis)"/>
    public static PermutationTestResult Paired<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Paired(x.AsReadOnlySpan(), y.AsReadOnlySpan(), statistic, iterations, rng, alternative);
    }

    /// <summary>Tests an association by permuting the observations of y relative to a fixed x.</summary>
    /// <remarks>
    /// Use <c>PearsonPairings</c> for Pearson correlation. For n observations there are n! pairings, counting
    /// equal values at different positions separately. Each randomized draw shuffles a fresh copy of y.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The samples differ in length or are empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The iteration count is not positive or the alternative is unknown.
    /// </exception>
    public static PermutationTestResult Pairings<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        Validate(x.Length, y.Length, statistic, iterations, rng, alternative, paired: true);
        var counts = new TailCounts(statistic(x, y));
        using var buffer = new PooledBuffer<T>(y.Length);
        var shuffled = buffer.Values;
        var exact = PairingCount(y.Length, iterations).HasValue;
        if (exact)
        {
            using var indices = new PooledBuffer<int>(y.Length);
            var order = indices.Values;
            for (var i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            do
            {
                for (var i = 0; i < order.Length; i++)
                {
                    shuffled[i] = y[order[i]];
                }

                counts.Add(statistic(x, shuffled));
            }
            while (NextPairing(order));
        }
        else
        {
            for (var i = 0; i < iterations; i++)
            {
                y.CopyTo(shuffled);
                rng.Shuffle(shuffled);
                counts.Add(statistic(x, shuffled));
            }
        }

        return counts.Result(exact, alternative);
    }

    /// <inheritdoc cref="Pairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int, IRandomSource, AlternativeHypothesis)"/>
    [OverloadResolutionPriority(-1)]
    public static PermutationTestResult Pairings<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
    {
        Validate(TensorViews.VectorLength(x), TensorViews.VectorLength(y), statistic, iterations, rng, alternative,
            paired: true);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return Pairings(first.Values, second.Values, statistic, iterations, rng, alternative);
    }

    /// <inheritdoc cref="Pairings{T}(ReadOnlySpan{T}, ReadOnlySpan{T},
    ///     Func{ReadOnlySpan{T}, ReadOnlySpan{T}, double}, int, IRandomSource, AlternativeHypothesis)"/>
    public static PermutationTestResult Pairings<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic,
        int iterations,
        IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Pairings(x.AsReadOnlySpan(), y.AsReadOnlySpan(), statistic, iterations, rng, alternative);
    }

    private static void Validate<T>(int xLength, int yLength,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic, int iterations, IRandomSource rng,
        AlternativeHypothesis alternative, bool paired)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentNullException.ThrowIfNull(rng);
        Validate(xLength, yLength, statistic, iterations, alternative, paired);
    }

    private static void Validate<T>(int xLength, int yLength,
        Func<ReadOnlySpan<T>, ReadOnlySpan<T>, double> statistic, int iterations,
        AlternativeHypothesis alternative, bool paired)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ValidateSamples(xLength, yLength, iterations, alternative, paired);
    }

    private static void ValidateSamples(int xLength, int yLength, int iterations,
        AlternativeHypothesis alternative, bool paired)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        StudentTInference.Validate(alternative);

        if (xLength == 0 || yLength == 0)
        {
            EmptySequenceException.Throw();
        }

        if (!paired)
        {
            // TwoSample pools both groups in one buffer.
            _ = checked(xLength + yLength);
        }
        else if (xLength != yLength)
        {
            NumericsArgumentException.Throw("Samples must be the same length.");
        }
    }

    // At 31 pairs even the largest int budget cannot cover all assignments.
    private static int? SwapCount(int length, int iterations) =>
        length < 31 && (1 << length) <= iterations ? 1 << length : null;

    // The number of pairings, or null if it exceeds the budget.
    private static int? PairingCount(int length, int iterations)
    {
        // Divide the budget before multiplying so the factorial never overflows.
        var count = 1;
        for (var i = 2; i <= length; i++)
        {
            if (count > iterations / i)
            {
                return null;
            }

            count *= i;
        }

        return count;
    }

    private static bool NextPairing(Span<int> order)
    {
        // Find the last ascent. Exchange its lower index with the next larger
        // index, then put the descending suffix back in increasing order.
        for (var i = order.Length - 2; i >= 0; i--)
        {
            if (order[i] < order[i + 1])
            {
                var j = order.Length - 1;
                while (order[j] < order[i])
                {
                    j--;
                }

                (order[i], order[j]) = (order[j], order[i]);
                order[(i + 1)..].Reverse();
                return true;
            }
        }

        return false;
    }

    // The number of partitions, or null if it exceeds the budget.
    private static int? PartitionCount(int length, int smaller, int iterations)
    {
        // C(length, k) increases up to the smaller group size. Stop as soon as it exceeds
        // the budget, so even the intermediate product fits in a long.
        var partitions = 1L;
        for (var k = 1; k <= smaller; k++)
        {
            partitions = partitions * (length - k + 1) / k;
            if (partitions > iterations)
            {
                return null;
            }
        }

        return (int)partitions;
    }

    private static bool NextPartition(Span<int> positions, int length)
    {
        // Advance the rightmost position with space left, then reset its suffix.
        for (var i = positions.Length - 1; i >= 0; i--)
        {
            if (positions[i] < length - positions.Length + i)
            {
                positions[i]++;
                for (var j = i + 1; j < positions.Length; j++)
                {
                    positions[j] = positions[j - 1] + 1;
                }

                return true;
            }
        }

        return false;
    }

    private struct TailCounts(double observed)
    {
        private const double Allowance = 1e-10;

        // Rounding in re-ordered sums, relative to the observation. This much always counts as a tie, as in SciPy.
        private readonly double _rounding = (100.0 / (1L << 52)) * Math.Abs(observed);

        // Differences that are a tie only if the range is large enough, which is not known until the end.
        private List<double>? _undecided;
        private double _lowest;
        private double _highest;
        private bool _invalid = !double.IsFinite(observed);
        private int _less;
        private int _greater;
        private int _total;

        public void Add(double value)
        {
            _total++;
            _invalid |= !double.IsFinite(value);
            if (_invalid)
            {
                return;
            }

            var difference = value - observed;
            _lowest = Math.Min(_lowest, difference);
            _highest = Math.Max(_highest, difference);
            var tied = value >= observed - _rounding && value <= observed + _rounding;

            // Keep distinct whole numbers outside the narrower rounding allowance separate.
            if (!tied && Math.Abs(difference) <= Allowance * Math.Abs(observed)
                && !(double.IsInteger(observed) && double.IsInteger(value)))
            {
                (_undecided ??= []).Add(difference);
            }
            else
            {
                Count(difference, tied);
            }
        }

        private void Count(double difference, bool tied)
        {
            if (tied || difference < 0)
            {
                _less++;
            }

            if (tied || difference > 0)
            {
                _greater++;
            }
        }

        public void Add(in TailCounts other)
        {
            _total += other._total;
            _invalid |= other._invalid;
            _less += other._less;
            _greater += other._greater;
            _lowest = Math.Min(_lowest, other._lowest);
            _highest = Math.Max(_highest, other._highest);
            if (other._undecided is { } undecided)
            {
                (_undecided ??= []).AddRange(undecided);
            }
        }

        public PermutationTestResult Result(bool exact, AlternativeHypothesis alternative)
        {
            // Decimals such as 1000.2 have a rounding error that a small difference of large values keeps. The range
            // limits the allowance for a statistic that is large itself, such as a sum of products. Two of those can
            // differ by less than 1e-10 of their size and not be equal.
            var tolerance = Allowance * (_highest - _lowest);
            foreach (var difference in _undecided ?? [])
            {
                Count(difference, Math.Abs(difference) <= tolerance);
            }

            var adjustment = exact ? 0.0 : 1.0;
            var less = (_less + adjustment) / (_total + adjustment);
            var greater = (_greater + adjustment) / (_total + adjustment);
            var pValue = alternative switch
            {
                AlternativeHypothesis.Less => less,
                AlternativeHypothesis.Greater => greater,
                _ => Math.Min(1.0, 2.0 * Math.Min(less, greater)),
            };
            return new PermutationTestResult
            {
                Statistic = observed,
                PValue = _invalid ? double.NaN : pValue,
                Alternative = alternative,
                Permutations = _total,
                IsExact = exact,
            };
        }
    }

#pragma warning restore RS0026
}
