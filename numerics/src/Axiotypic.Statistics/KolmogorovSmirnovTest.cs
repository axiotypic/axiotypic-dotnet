// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// The Kolmogorov-Smirnov test of whether two independent samples come from the same distribution.
/// </summary>
/// <remarks>
/// For any value, each sample has a share of its observations at or below that value. The test finds the value where the
/// two shares differ most. It can detect a difference in position, spread or shape. The observations must be independent,
/// so do not use it for repeated measurements of the same subjects.
/// </remarks>
public static class KolmogorovSmirnovTest
{
    // The largest product of the sample sizes for which Automatic is exact.
    internal const long LargestAutomaticProduct = 100_000_000;

    // A scaled proportion below this cannot change a result, which is zero below about 1e-170 at the same scale.
    private const double Negligible = 1e-200;

    // A double holds every whole number up to this one.
    private const long LargestExactCount = 1L << 53;

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the samples separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests whether two independent samples come from the same distribution.</summary>
    /// <remarks>
    /// <para>
    /// The gap at a value is the share of <paramref name="x"/> at or below it, less the share of <paramref name="y"/> at
    /// or below it. <see cref="AlternativeHypothesis.TwoSided"/> takes the largest gap in either direction. If several gaps
    /// are equally large, the result gives the smallest value at which one occurs.
    /// </para>
    /// <para>
    /// <see cref="AlternativeHypothesis.Greater"/> takes the largest gap above zero, so it looks for some value with a larger
    /// share of <paramref name="x"/> at or below it. <see cref="AlternativeHypothesis.Less"/> takes the largest gap below
    /// zero. SciPy and R use the same names. If all of a population is moved to smaller values, its share is larger, so
    /// the direction is the opposite of the one in <see cref="TTest"/>. But a small p-value does not show that values in
    /// <paramref name="x"/> tend to be smaller. A difference in spread alone can make both one-sided p-values small.
    /// </para>
    /// <para>
    /// The exact p-value keeps all the observations and supposes that every way to share them out between two samples of
    /// these sizes is equally likely. It is the proportion of those ways with a gap at least as large. This allows for
    /// ties, so the observations can be rounded or discrete. The time grows at most with the product of the sample sizes. A
    /// two-sided test is much faster for a small gap.
    /// </para>
    /// <para>
    /// The approximation is Smirnov's, for large samples from a continuous distribution. With <c>z²</c> equal to
    /// <c>D² m n / (m + n)</c> for a statistic D and sample sizes m and n, a one-sided p-value is <c>exp(−2 z²)</c> and a
    /// two-sided one is <c>2 (exp(−2 z²) − exp(−8 z²) + exp(−18 z²) − …)</c>.
    /// </para>
    /// <para>
    /// The approximate p-value is usually too large. These are the largest errors found for samples without ties, and not
    /// limits. With at least 10,000 values in each sample, it was up to 3% too large where the exact p-value is near 0.05,
    /// and up to 5% where that is near 0.001. Sizes that are nearly equal are the worst. The size of the smaller sample
    /// matters most. With 100 values against a million, the errors reached 11% and 20%. With 10 values against a million,
    /// the approximate p-value was up to 1.5, 2.5 and 16 times an exact one near 0.05, 0.001 and 10⁻⁶. Ties make it larger
    /// still.
    /// </para>
    /// <para>
    /// <see cref="PValueMethod.Automatic"/> is exact if the product of the sample sizes is at most 100,000,000, as for two
    /// samples of 10,000. <see cref="PValueMethod.Exact"/> has no limit.
    /// </para>
    /// <para>
    /// See <see href="https://doi.org/10.1214/aoms/1177730256">Smirnov (1948)</see> for the two-sided approximation and
    /// <see href="https://doi.org/10.1007/BF02589501">Hodges (1958)</see> for exact tests without ties.
    /// </para>
    /// </remarks>
    /// <param name="x">The first sample, in any order. Its values can be infinite.</param>
    /// <param name="y">The second sample, in any order. Its values can be infinite.</param>
    /// <param name="alternative">Which gaps count.</param>
    /// <param name="method">How to calculate the p-value.</param>
    /// <returns>The largest gap, where it occurs and the p-value.</returns>
    /// <exception cref="EmptySequenceException">A sample is empty.</exception>
    /// <exception cref="NumericsArgumentException">A value is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative or the method is not a named one.</exception>
    /// <exception cref="OverflowException">
    /// The two samples together have more than <see cref="Array.MaxLength"/> observations.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] x = [1, 2];
    /// double[] y = [3, 4];
    /// var test = KolmogorovSmirnovTest.TwoSample(x, y);
    /// double gap = test.Statistic;     // 1
    /// double location = test.Location; // 2, where all of x and none of y is at or below
    /// double p = test.PValue;          // 1/3
    /// </code>
    /// There are six ways to choose which two of the four values are in the first sample. Two of them separate the samples
    /// completely.
    /// </example>
    public static KolmogorovSmirnovTestResult TwoSample<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic)
        where T : struct, INumber<T>
    {
        Validate(x.Length, y.Length, alternative, method);
        var count = x.Length + y.Length;

        using var bufferX = new PooledBuffer<T>(x.Length);
        using var bufferY = new PooledBuffer<T>(y.Length);
        using var endBuffer = new PooledBuffer<bool>(count);
        CopySorted(x, bufferX.Values, nameof(x));
        CopySorted(y, bufferY.Values, nameof(y));
        var ends = endBuffer.Values;
        var (gap, location, distinct) = FindLargestGap<T>(bufferX.Values, bufferY.Values, alternative, ends);

        // Neither product can overflow, because both sizes are below 2³¹.
        var product = (long)x.Length * y.Length;
        var statistic = (double)Math.Abs(gap) / product;
        var isExact = method == PValueMethod.Exact
            || (method == PValueMethod.Automatic && product <= LargestAutomaticProduct);

        return new KolmogorovSmirnovTestResult
        {
            Statistic = statistic,
            Location = location,
            Sign = Math.Sign(gap),
            PValue = gap == 0 ? 1.0
                : isExact ? GetExactPValue(x.Length, y.Length, Math.Abs(gap), alternative, ends)
                : GetApproximatePValue(x.Length, y.Length, statistic, alternative),
            Alternative = alternative,
            Method = isExact ? PValueMethod.Exact : PValueMethod.Approximate,
            HasTies = distinct < count,
        };
    }

    /// <summary>Tests whether two independent rank-one samples come from the same distribution.</summary>
    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, AlternativeHypothesis, PValueMethod)"/>
    [OverloadResolutionPriority(-1)]
    public static KolmogorovSmirnovTestResult TwoSample<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic)
        where T : struct, INumber<T>
    {
        Validate(TensorViews.VectorLength(x), TensorViews.VectorLength(y), alternative, method);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return TwoSample(first.Values, second.Values, alternative, method);
    }

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, AlternativeHypothesis, PValueMethod)"/>
    public static KolmogorovSmirnovTestResult TwoSample<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return TwoSample(x.AsReadOnlySpan(), y.AsReadOnlySpan(), alternative, method);
    }
#pragma warning restore RS0026

    private static void Validate(int lengthX, int lengthY, AlternativeHypothesis alternative, PValueMethod method)
    {
        if (lengthX == 0 || lengthY == 0)
        {
            throw new EmptySequenceException("Each sample needs at least one value.");
        }

        StudentTInference.Validate(alternative);
        if (method is not (PValueMethod.Automatic or PValueMethod.Exact or PValueMethod.Approximate))
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "The method is not known.");
        }

        // A tensor can repeat one stored value, so check before anything copies the samples.
        if ((long)lengthX + lengthY > Array.MaxLength)
        {
            throw new OverflowException("The two samples together have too many observations.");
        }
    }

    private static void CopySorted<T>(ReadOnlySpan<T> sample, Span<T> sorted, string name)
        where T : struct, INumber<T>
    {
        foreach (var value in sample)
        {
            if (T.IsNaN(value))
            {
                throw new NumericsArgumentException("The sample has a missing value.", name);
            }
        }

        sample.CopyTo(sorted);
        sorted.Sort();
    }

    /// <summary>
    /// Finds the largest gap, as a whole number of steps of one over the product of the sample sizes, and marks the
    /// position of the last of each run of equal values in the pooled order.
    /// </summary>
    /// <remarks>
    /// Whole numbers decide exactly which gaps are equal. Shares rounded to a <see cref="double"/> would not.
    /// </remarks>
    private static (long Gap, double Location, int Distinct) FindLargestGap<T>(
        ReadOnlySpan<T> x, ReadOnlySpan<T> y, AlternativeHypothesis alternative, Span<bool> ends)
        where T : struct, INumber<T>
    {
        ends.Clear();
        var (largest, size) = (0L, 0L);
        var location = double.NaN;
        var distinct = 0;

        for (var (i, j) = (0, 0); i < x.Length || j < y.Length;)
        {
            var value = j == y.Length || (i < x.Length && x[i] <= y[j]) ? x[i] : y[j];
            while (i < x.Length && x[i] == value)
            {
                i++;
            }

            while (j < y.Length && y[j] == value)
            {
                j++;
            }

            ends[i + j - 1] = true;
            distinct++;
            var gap = ((long)i * y.Length) - ((long)j * x.Length);
            var counted = alternative switch
            {
                AlternativeHypothesis.Greater => gap,
                AlternativeHypothesis.Less => -gap,
                _ => Math.Abs(gap),
            };

            if (counted > size)
            {
                (largest, size) = (gap, counted);

                // Adding zero turns negative zero into zero, so that exchanging the samples cannot change the result.
                location = NumericsNumberHelper.ConvertInputChecked<T, double>(value) + 0.0;
            }
        }

        return (largest, location, distinct);
    }

    /// <summary>
    /// Gets the proportion of the ways to share out the pooled values that have a gap of at least <paramref name="gap"/>
    /// at the end of a run of equal values.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Take the pooled values in order. After k of them, j belong to the smaller sample and k − j to the larger. Each way
    /// to share them out is a path of j, and every path is equally likely. Among the paths that reach a given j after k
    /// values, the last value belongs to the smaller sample in j out of k. So the proportion of paths that have met a
    /// large gap follows from the two proportions after k − 1 values. Adding only positive numbers keeps the digits of a
    /// small p-value.
    /// </para>
    /// <para>
    /// If a double holds the number of all paths, the calculation counts the paths with no large gap instead. Then the
    /// p-value is the nearest double, and one of exactly 1/20 does not end up above 0.05.
    /// </para>
    /// </remarks>
    private static double GetExactPValue(
        int lengthX, int lengthY, long gap, AlternativeHypothesis alternative, ReadOnlySpan<bool> ends)
    {
        var smaller = Math.Min(lengthX, lengthY);
        var larger = Math.Max(lengthX, lengthY);
        var count = smaller + larger;

        // A path is too high if j is too large and too low if it is too small. The gap is positive when the first sample
        // has the larger share, so its sign decides which of the two a one-sided test looks at.
        var countsHigh = alternative == AlternativeHypothesis.TwoSided
            || alternative == AlternativeHypothesis.Greater == lengthX < lengthY;
        var countsLow = alternative == AlternativeHypothesis.TwoSided || !countsHigh;

        var paths = CountPaths(smaller, count);
        var isCounting = paths > 0;

        // The value for a path that has already met a large gap: none left to count, or a scaled proportion of one.
        var met = isCounting ? 0.0 : DiscreteDistribution.TailScale;

        // The value for j is at j + 1, so that there is something to read below zero.
        using var buffer = new PooledBuffer<double>(smaller + 2);
        var values = buffer.Values;
        values.Fill(met);
        values[1] = isCounting ? 1.0 : 0.0;

        // Outside this range of j every path has already met a large gap, or j is impossible.
        var (low, high) = (0, 0);

        // The proportions from the first to the last of these are zero, so they need no work. The range is empty once the
        // paths from both sides meet, and when counting.
        var (firstZero, lastZero) = (0, isCounting ? -1 : 0);

        for (var k = 1; k <= count; k++)
        {
            low = Math.Max(low, k - larger);
            high = Math.Min(high + 1, smaller);

            // Going down, each step reads the values for k − 1 values before it replaces them.
            if (isCounting)
            {
                for (var j = high; j >= low; j--)
                {
                    values[j + 1] += values[j];
                }
            }
            else if (firstZero > lastZero)
            {
                Advance(values, k, low, high);
            }
            else
            {
                Advance(values, k, Math.Max(low, lastZero + 1), high);
                Advance(values, k, low, Math.Min(firstZero, high));

                // The value above the lowest zero is no longer zero, because it adds the one below it. A proportion that is
                // far too small to change the result counts as zero. Calculating with such small numbers is very slow.
                firstZero++;
                while (firstZero > low && values[firstZero] < Negligible)
                {
                    firstZero--;
                    values[firstZero + 1] = 0.0;
                }

                while (lastZero < high && values[lastZero + 2] < Negligible)
                {
                    lastZero++;
                    values[lastZero + 1] = 0.0;
                }
            }

            // Equal values enter together, so only the end of a run shows a gap.
            if (!ends[k - 1])
            {
                continue;
            }

            // The gap is j × larger − (k − j) × smaller, or j × count − k × smaller.
            var center = (long)k * smaller;
            if (countsHigh)
            {
                for (var limit = center + gap; high >= low && (long)high * count >= limit; high--)
                {
                    values[high + 1] = met;
                }
            }

            if (countsLow)
            {
                for (var limit = center - gap; low <= high && (long)low * count <= limit; low++)
                {
                    values[low + 1] = met;
                }
            }

            if (low > high)
            {
                return 1.0;
            }

            if (firstZero <= lastZero)
            {
                (firstZero, lastZero) = (Math.Max(firstZero, low), Math.Min(lastZero, high));
            }
        }

        var result = values[smaller + 1];
        return isCounting ? (paths - result) / paths : result / met;
    }

    /// <summary>
    /// Averages the proportions after k − 1 values into those after k, for each j from <paramref name="low"/> to
    /// <paramref name="high"/>.
    /// </summary>
    private static void Advance(Span<double> values, int k, int low, int high)
    {
        var scale = 1.0 / k;
        for (var j = high; j >= low; j--)
        {
            values[j + 1] = ((values[j + 1] * (k - j)) + (values[j] * j)) * scale;
        }
    }

    /// <summary>Gets the number of ways to choose the smaller sample, or 0 if a double may not hold it.</summary>
    private static long CountPaths(int smaller, int count)
    {
        var paths = 1L;
        for (var i = 1; i <= smaller; i++)
        {
            var next = (UInt128)paths * (uint)(count - smaller + i) / (uint)i;
            if (next > LargestExactCount)
            {
                return 0;
            }

            paths = (long)next;
        }

        return paths;
    }

    private static double GetApproximatePValue(
        int lengthX, int lengthY, double statistic, AlternativeHypothesis alternative)
    {
        var square = statistic * statistic * lengthX * lengthY / ((double)lengthX + lengthY);
        if (alternative != AlternativeHypothesis.TwoSided)
        {
            return Math.Exp(-2.0 * square);
        }

        if (square < 1.0)
        {
            // The usual series needs many terms here. This one has the same sum, by the transformation of theta functions.
            var ratio = Math.PI * Math.PI / (8.0 * square);
            var sum = Math.Exp(-ratio) + Math.Exp(-9.0 * ratio) + Math.Exp(-25.0 * ratio);
            return 1.0 - (Math.Sqrt(2.0 * Math.PI / square) * sum);
        }

        if (square > 30.0)
        {
            // The other terms no longer count. The first can round to zero before it is doubled.
            var root = Math.Exp(-square);
            return 2.0 * root * root;
        }

        // The next term is below 1e-21 times the first.
        return 2.0 * (Math.Exp(-2.0 * square) - Math.Exp(-8.0 * square) + Math.Exp(-18.0 * square)
            - Math.Exp(-32.0 * square));
    }
}
