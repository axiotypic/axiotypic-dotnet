// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The Wilcoxon signed-rank test of paired differences.</summary>
/// <remarks>
/// <para>
/// The null hypothesis is that the differences are symmetric about zero, so that each is as likely to be positive as
/// negative whatever its size. The test ranks the sizes of the differences, with 1 for the smallest, and compares the
/// sum of the ranks of the positive differences with that of the negative ones. It drops differences of zero first, and
/// gives equal sizes their mean rank.
/// </para>
/// <para>
/// A small p-value is evidence of a shift only if the differences are symmetric about some value. If their distribution
/// leans to one side, the test can reject although their median is zero. The pairs must be independent of each other.
/// </para>
/// <para>
/// <see cref="PValueMethod.Exact"/> counts every way to give the ranks a sign, also with ties. It takes at most 1,000
/// differences that are not zero. <see cref="PValueMethod.Approximate"/> uses a normal distribution whose variance allows
/// for ties. <see cref="PValueMethod.Automatic"/> is exact for up to 200 differences that are not zero.
/// </para>
/// <para>
/// For 200 differences of varied sizes, the approximation is within about 4% of an exact p-value near 0.01, and further
/// from a smaller one. If nearly all have the same size, it can be 18% from it. Ask for
/// <see cref="PValueMethod.Exact"/> then.
/// </para>
/// <para>
/// Differences are compared as <see cref="double"/> values. Subtracting measurements that a <see cref="double"/> rounds
/// can change which are equal: 0.3 − 0.2 and 0.2 − 0.1 differ in their last digits. Pass <see cref="decimal"/> values,
/// or whole numbers of the smallest unit, to keep such ties. Their differences are exact until they round to a
/// <see cref="double"/>.
/// </para>
/// </remarks>
public static class WilcoxonSignedRankTest
{
    private const int LargestAutomaticCount = 200;

    // The number of ways to choose the signs is then below 2^1024, so a double can hold every count. The time grows with
    // the cube of this limit.
    private const int LargestExactCount = 1000;

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the values separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>
    /// Tests whether the paired differences <c>x[i] − y[i]</c> are symmetric about zero. Each position must refer to the
    /// same subject in both samples.
    /// </summary>
    /// <param name="x">The first value of each of at least one pair.</param>
    /// <param name="y">The second value of each pair.</param>
    /// <param name="alternative">
    /// The alternative hypothesis. <see cref="AlternativeHypothesis.Greater"/> looks for x above y.
    /// </param>
    /// <param name="method">How to calculate the p-value.</param>
    /// <param name="continuityCorrection">
    /// Whether the approximation adds half a unit to the rank sum in the tail, to allow for its steps. The exact
    /// calculation ignores this.
    /// </param>
    /// <returns>
    /// The rank sums and the p-value. If every difference is zero, the exact p-value is 1 and the approximate one is NaN.
    /// </returns>
    /// <exception cref="NumericsArgumentException">
    /// The samples differ in length, there are no pairs, or a value is missing or infinite.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The alternative or the method is not a named one, or the exact calculation has more than 1,000 differences that are
    /// not zero.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] before = [10, 12, 9, 11, 14, 10];
    /// double[] after = [11, 15, 9, 16, 12, 14];
    /// var test = WilcoxonSignedRankTest.Paired&lt;double, double&gt;(after, before);
    /// double gains = test.PositiveRankSum;  // 13
    /// double losses = test.NegativeRankSum; // 2
    /// double p = test.PValue;               // 6/32 = 0.1875
    /// </code>
    /// The differences are 1, 3, 0, 5, −2 and 4. Passing the later measurements first makes a gain positive.
    /// </example>
    public static WilcoxonSignedRankTestResult Paired<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic,
        bool continuityCorrection = true)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        Validate(alternative, method);

        if (x.Length != y.Length)
        {
            throw new NumericsArgumentException("Samples must be the same length.", nameof(y));
        }

        if (x.IsEmpty)
        {
            throw new NumericsArgumentException("The test needs at least one pair.", nameof(x));
        }

        ValidateFinite(x, nameof(x));
        ValidateFinite(y, nameof(y));
        using var buffer = new PooledBuffer<double>(x.Length);
        var differences = buffer.Values;

        // A difference of finite values can overflow, and half of it cannot. Halving changes no rank.
        if (!TrySubtract(x, y, 1.0, differences))
        {
            _ = TrySubtract(x, y, 0.5, differences);
        }

        return Test(differences, alternative, method, continuityCorrection);
    }

    /// <summary>Tests paired observations from two rank-one tensors.</summary>
    /// <inheritdoc cref="Paired{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, AlternativeHypothesis, PValueMethod, bool)"/>
    [OverloadResolutionPriority(-1)]
    public static WilcoxonSignedRankTestResult Paired<TX, TY>(
        ReadOnlyTensorSpan<TX> x,
        ReadOnlyTensorSpan<TY> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic,
        bool continuityCorrection = true)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return Paired(first.Values, second.Values, alternative, method, continuityCorrection);
    }

    /// <inheritdoc cref="Paired{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, AlternativeHypothesis, PValueMethod, bool)"/>
    public static WilcoxonSignedRankTestResult Paired<TX, TY>(
        IReadOnlySeries<TX> x,
        IReadOnlySeries<TY> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic,
        bool continuityCorrection = true)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Paired(x.AsReadOnlySpan(), y.AsReadOnlySpan(), alternative, method, continuityCorrection);
    }

    /// <summary>Tests whether differences that you have already calculated are symmetric about zero.</summary>
    /// <param name="differences">At least one difference. They stay as they are.</param>
    /// <param name="alternative">
    /// The alternative hypothesis. <see cref="AlternativeHypothesis.Greater"/> looks for differences above zero.
    /// </param>
    /// <param name="method">How to calculate the p-value.</param>
    /// <param name="continuityCorrection">
    /// Whether the approximation adds half a unit to the rank sum in the tail, to allow for its steps. The exact
    /// calculation ignores this.
    /// </param>
    /// <returns>
    /// The rank sums and the p-value. If every difference is zero, the exact p-value is 1 and the approximate one is NaN.
    /// </returns>
    /// <exception cref="NumericsArgumentException">There are no differences, or one is missing or infinite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The alternative or the method is not a named one, or the exact calculation has more than 1,000 differences that are
    /// not zero.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// int[] differences = [1, 2, 3];
    /// var test = WilcoxonSignedRankTest.Differences&lt;int&gt;(differences);
    /// double p = test.PValue; // 2 of the 8 ways to choose the signs, or 0.25
    /// </code>
    /// </example>
    public static WilcoxonSignedRankTestResult Differences<T>(
        ReadOnlySpan<T> differences,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic,
        bool continuityCorrection = true)
        where T : struct, INumberBase<T>
    {
        Validate(alternative, method);

        if (differences.IsEmpty)
        {
            throw new NumericsArgumentException("The test needs at least one difference.", nameof(differences));
        }

        ValidateFinite(differences, nameof(differences));
        using var buffer = new PooledBuffer<double>(differences.Length);
        var values = buffer.Values;

        for (var i = 0; i < values.Length; i++)
        {
            values[i] = Subtract(differences[i], T.Zero, 1.0);

            if (!double.IsFinite(values[i]))
            {
                throw new NumericsArgumentException("A difference is too large for a double.", nameof(differences));
            }
        }

        return Test(values, alternative, method, continuityCorrection);
    }

    /// <summary>Tests differences in a rank-one tensor.</summary>
    /// <inheritdoc cref="Differences{T}(ReadOnlySpan{T}, AlternativeHypothesis, PValueMethod, bool)"/>
    [OverloadResolutionPriority(-1)]
    public static WilcoxonSignedRankTestResult Differences<T>(
        ReadOnlyTensorSpan<T> differences,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic,
        bool continuityCorrection = true)
        where T : struct, INumberBase<T>
    {
        using var values = new TensorSample<T>(differences);
        return Differences(values.Values, alternative, method, continuityCorrection);
    }

    /// <inheritdoc cref="Differences{T}(ReadOnlySpan{T}, AlternativeHypothesis, PValueMethod, bool)"/>
    public static WilcoxonSignedRankTestResult Differences<T>(
        IReadOnlySeries<T> differences,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        PValueMethod method = PValueMethod.Automatic,
        bool continuityCorrection = true)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(differences);
        return Differences(differences.AsReadOnlySpan(), alternative, method, continuityCorrection);
    }

#pragma warning restore RS0026

    private static void Validate(AlternativeHypothesis alternative, PValueMethod method)
    {
        StudentTInference.Validate(alternative);

        if (method is not (PValueMethod.Automatic or PValueMethod.Exact or PValueMethod.Approximate))
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "The method is not known.");
        }
    }

    private static void ValidateFinite<T>(ReadOnlySpan<T> values, string name)
        where T : struct, INumberBase<T>
    {
        foreach (var value in values)
        {
            if (!T.IsFinite(value))
            {
                throw new NumericsArgumentException("Every value must be finite.", name);
            }
        }
    }

    private static bool TrySubtract<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, double scale, Span<double> differences)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        for (var i = 0; i < differences.Length; i++)
        {
            differences[i] = Subtract(x[i], y[i], scale);

            if (!double.IsFinite(differences[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Subtracts and rounds once if it can, so that equal differences stay equal.</summary>
    private static double Subtract<TX, TY>(TX x, TY y, double scale)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        return (!NumericsNumberHelper.ConvertsExactlyToDouble<TX>() || !NumericsNumberHelper.ConvertsExactlyToDouble<TY>())
            && ExactUnits<TX>.IsExact && ExactUnits<TY>.IsExact
            ? ExactUnits.Subtract(x, y, scale)
            : (NumericsNumberHelper.ConvertInputChecked<TX, double>(x) * scale)
                - (NumericsNumberHelper.ConvertInputChecked<TY, double>(y) * scale);
    }

    private static WilcoxonSignedRankTestResult Test(
        Span<double> differences, AlternativeHypothesis alternative, PValueMethod method, bool continuityCorrection)
    {
        var count = 0;
        foreach (var difference in differences)
        {
            if (difference != 0.0)
            {
                differences[count++] = difference;
            }
        }

        if (method == PValueMethod.Exact && count > LargestExactCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(method), method, $"The exact test takes at most {LargestExactCount} differences that are not zero.");
        }

        using var sizeBuffer = new PooledBuffer<double>(count);
        using var rankBuffer = new PooledBuffer<double>(count);
        var sizes = sizeBuffer.Values;
        var ranks = rankBuffer.Values;

        for (var i = 0; i < count; i++)
        {
            sizes[i] = Math.Abs(differences[i]);
        }

        _ = Stats.TryGetMeanRanks<double>(sizes, ranks, out var ties);

        // Twice a mean rank is a whole number, and so are these sums. Together they are n (n + 1).
        var (positive, negative) = (0L, 0L);
        for (var i = 0; i < count; i++)
        {
            var twice = (long)(2.0 * ranks[i]);
            if (differences[i] > 0.0)
            {
                positive += twice;
            }
            else
            {
                negative += twice;
            }
        }

        var isExact = method == PValueMethod.Exact || (method == PValueMethod.Automatic && count <= LargestAutomaticCount);

        // Exchanging all signs exchanges the sums, so a large positive sum is as likely as a small negative one.
        var smaller = alternative switch
        {
            AlternativeHypothesis.Greater => negative,
            AlternativeHypothesis.Less => positive,
            _ => Math.Min(positive, negative),
        };
        var tail = isExact
            ? GetExactTail(ranks, smaller, positive + negative)
            : GetNormalTail(count, ties, (smaller - ((positive + negative) / 2)) / 2.0, continuityCorrection);

        return new WilcoxonSignedRankTestResult
        {
            PositiveRankSum = positive / 2.0,
            NegativeRankSum = negative / 2.0,
            NonzeroCount = count,
            Alternative = alternative,
            Method = isExact ? PValueMethod.Exact : PValueMethod.Approximate,
            PValue = alternative == AlternativeHypothesis.TwoSided ? Math.Min(1.0, 2.0 * tail) : tail,
        };
    }

    /// <summary>Gets the probability of a rank sum of at most half of <paramref name="twiceSum"/>.</summary>
    private static double GetExactTail(ReadOnlySpan<double> ranks, long twiceSum, long twiceTotal)
    {
        // Count the smaller side. A sum above the middle leaves the sums that are more than it.
        if (twiceSum > twiceTotal / 2)
        {
            return 1.0 - GetExactTail(ranks, twiceTotal - twiceSum - 1, twiceTotal);
        }

        if (twiceSum < 0)
        {
            return 0.0;
        }

        // Without half ranks, every sum is a whole number, and half of the array is enough.
        var step = 2;
        foreach (var rank in ranks)
        {
            if (!double.IsInteger(rank))
            {
                step = 1;
                break;
            }
        }

        // ways[s] is the number of ways to choose which ranks to add so that they give s. Each rank is in the sum or not.
        var ways = new double[(twiceSum / step) + 1];
        ways[0] = 1.0;

        foreach (var rank in ranks)
        {
            var units = (int)(2.0 * rank) / step;
            for (var sum = ways.Length - 1; sum >= units; sum--)
            {
                ways[sum] += ways[sum - units];
            }
        }

        // Add the small counts first.
        var tail = 0.0;
        foreach (var count in ways)
        {
            tail += count;
        }

        return Math.ScaleB(tail, -ranks.Length);
    }

    /// <summary>Gets the normal approximation of the probability of a rank sum, from its distance to the mean.</summary>
    private static double GetNormalTail(int count, UInt128 ties, double distance, bool continuityCorrection)
    {
        if (count == 0)
        {
            return double.NaN;
        }

        // Without ties, the variance is n (n + 1) (2 n + 1) / 24. Each group of t equal sizes takes (t³ − t) / 48 from it.
        double n = count;
        var variance = ((n * (n + 1.0) * ((2.0 * n) + 1.0)) - ((double)ties / 2.0)) / 24.0;
        var corrected = continuityCorrection ? distance + 0.5 : distance;
        return NormalDistribution.Standard.CumulativeProbability(corrected / Math.Sqrt(variance));
    }
}
