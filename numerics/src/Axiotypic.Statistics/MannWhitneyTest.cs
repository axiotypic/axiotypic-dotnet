// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// The Mann-Whitney U test, also called the Wilcoxon rank-sum test. It compares two independent samples by the order of
/// their values.
/// </summary>
/// <remarks>
/// <para>
/// U counts the pairs, one value from each sample, in which the first sample has the larger value. The null hypothesis is
/// that both samples come from the same distribution. Every way to assign the group labels to the observed values is then
/// equally likely, and U is near half the number of pairs. The observations must be independent, both between the samples
/// and within each. For paired observations, use a test of the differences.
/// </para>
/// <para>
/// A small p-value is evidence that the distributions differ. It measures a shift in location only if you can assume that
/// one distribution is the other moved up or down, with the same shape and spread. The medians, the means and every
/// quantile then differ by the same amount. Without that assumption, the test can give a small p-value for samples with
/// equal medians. See <see href="https://doi.org/10.1136/bmj.323.7309.391">Hart (2001)</see>.
/// </para>
/// <para>
/// See <see href="https://doi.org/10.1214/aoms/1177730491">Mann and Whitney (1947)</see> for the statistic and its
/// distribution without ties.
/// </para>
/// </remarks>
public static partial class MannWhitneyTest
{
    // The time of the exact calculation grows with the square of the number of pairs.
    private const long LargestExactPairs = 10_000;

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the samples separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests whether two independent samples come from the same distribution.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="RankTestMethod.Exact"/> counts how many assignments of the group labels give a U at least as extreme. It
    /// keeps repeated values as separate observations, so ties need no approximation. If the number of assignments is at
    /// most 2⁵³, which includes any two samples with up to 56 values in all, the p-value is that fraction rounded once.
    /// Otherwise the relative rounding error is below about 1e-12.
    /// </para>
    /// <para>
    /// The exact calculation takes samples whose sizes have a product of at most 10,000, such as 100 against 100. Beyond
    /// that, <see cref="RankTestMethod.Automatic"/> uses a normal approximation, and a request for
    /// <see cref="RankTestMethod.Exact"/> throws. The approximation is poor if either sample has only a few values, however
    /// many the other has. It can also be poor for two large samples if nearly all the values are equal, and it is poor for
    /// very small p-values.
    /// </para>
    /// <para>
    /// A two-sided test doubles the smaller one-sided p-value, up to 1. If all the values are equal, only one U is
    /// possible, and every p-value is 1.
    /// </para>
    /// <para>
    /// The result depends only on the order of the values, so an infinity counts as the largest or smallest value. Values
    /// tie only if they are exactly equal. Round calculated values first if tiny differences should not count. The test
    /// sorts copies in buffers rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </para>
    /// </remarks>
    /// <param name="x">The first sample.</param>
    /// <param name="y">The second sample.</param>
    /// <param name="alternative">
    /// The alternative hypothesis. <see cref="AlternativeHypothesis.Greater"/> looks for larger values in
    /// <paramref name="x"/> than in <paramref name="y"/>, and <see cref="AlternativeHypothesis.Less"/> for smaller ones.
    /// </param>
    /// <param name="method">How to calculate the p-value.</param>
    /// <returns>
    /// U for <paramref name="x"/>, the p-value and the calculation that gave it. U and the p-value are NaN if a value of
    /// either sample is missing.
    /// </returns>
    /// <exception cref="EmptySequenceException">Either sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative or the method is not a named one.</exception>
    /// <exception cref="NumericsArgumentException">
    /// The method is <see cref="RankTestMethod.Exact"/>, and the product of the sample sizes is more than 10,000.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] first = [1, 2];
    /// double[] second = [3, 4];
    /// var test = MannWhitneyTest.TwoSample(first, second);
    /// double u = test.Statistic;           // 0, because no value of the first sample is larger
    /// double p = test.PValue;              // 1/3
    /// RankTestMethod method = test.Method; // Exact
    /// </code>
    /// One of the six ways to assign the labels gives a U this small, so the one-sided p-value is 1/6.
    /// </example>
    public static MannWhitneyTestResult TwoSample<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        method = ChooseMethod(x.Length, y.Length, alternative, method);
        if (HasMissing(x) || HasMissing(y))
        {
            return CreateResult(double.NaN, double.NaN);
        }

        using var first = new PooledBuffer<T>(x.Length);
        using var second = new PooledBuffer<T>(y.Length);
        x.CopyTo(first.Values);
        y.CopyTo(second.Values);
        first.Values.Sort();
        second.Values.Sort();

        // Only the exact calculation needs the sizes of the ties. They fit in an int with room to spare.
        var isExact = method == RankTestMethod.Exact;
        using var ties = new PooledBuffer<int>(isExact ? x.Length + y.Length : 0);
        var ranks = RankSummary.Create<T>(first.Values, second.Values, ties.Values);
        var pValue = isExact
            ? GetExactPValue(ties.Values[..ranks.TieCount], ranks.DoubledU, x.Length, y.Length, alternative)
            : GetNormalPValue(ranks.DoubledU, x.Length, y.Length, ranks.TieCubes, alternative,
                method == RankTestMethod.NormalWithContinuityCorrection);
        return CreateResult(0.5 * ranks.DoubledU, pValue);

        MannWhitneyTestResult CreateResult(double statistic, double probability) => new()
        {
            Statistic = statistic,
            PValue = probability,
            Alternative = alternative,
            Method = method,
        };
    }

    /// <summary>Tests whether two independent rank-one samples come from the same distribution.</summary>
    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, AlternativeHypothesis, RankTestMethod)"/>
    /// <exception cref="OverflowException">
    /// A tensor has more than <see cref="int.MaxValue"/> values, whatever the method.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public static MannWhitneyTestResult TwoSample<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        // A single stored value can stand for a long vector, so check the lengths before copying either sample.
        ChooseMethod(TensorViews.VectorLength(x), TensorViews.VectorLength(y), alternative, method);
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return TwoSample(first.Values, second.Values, alternative, method);
    }

    /// <inheritdoc cref="TwoSample{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, AlternativeHypothesis, RankTestMethod)"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static MannWhitneyTestResult TwoSample<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return TwoSample(x.AsReadOnlySpan(), y.AsReadOnlySpan(), alternative, method);
    }

#pragma warning restore RS0026

    /// <summary>Checks the arguments, and replaces <see cref="RankTestMethod.Automatic"/> with a calculation.</summary>
    private static RankTestMethod ChooseMethod(
        int xLength, int yLength, AlternativeHypothesis alternative, RankTestMethod method)
    {
        StudentTInference.Validate(alternative);
        if (method is < RankTestMethod.Automatic or > RankTestMethod.NormalWithoutContinuityCorrection)
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "The method is unknown.");
        }

        if (xLength == 0 || yLength == 0)
        {
            EmptySequenceException.Throw();
        }

        var pairs = (long)xLength * yLength;
        if (method == RankTestMethod.Exact && pairs > LargestExactPairs)
        {
            throw new NumericsArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"An exact Mann-Whitney test takes samples whose sizes have a product of at most {LargestExactPairs}. Here it is {pairs}. Use Automatic or a normal approximation."),
                nameof(method));
        }

        return method != RankTestMethod.Automatic ? method
            : pairs <= LargestExactPairs ? RankTestMethod.Exact
            : RankTestMethod.NormalWithContinuityCorrection;
    }

    private static bool HasMissing<T>(ReadOnlySpan<T> sample)
        where T : struct, INumber<T>
    {
        foreach (var value in sample)
        {
            if (T.IsNaN(value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the p-value from a normal distribution with the mean and variance of U, given the ties.</summary>
    /// <param name="doubledU">Twice U for the first sample.</param>
    /// <param name="first">The size of the first sample.</param>
    /// <param name="second">The size of the second sample.</param>
    /// <param name="tieCubes">The sum of t³ − t over the distinct values, where t observations have the value.</param>
    /// <param name="alternative">The direction to test.</param>
    /// <param name="continuityCorrection">Whether to start the tail half a unit earlier.</param>
    internal static double GetNormalPValue(long doubledU, long first, long second, UInt128 tieCubes,
        AlternativeHypothesis alternative, bool continuityCorrection)
    {
        // The variance of U is (first second / 12) (n + 1 - tieCubes / (n (n - 1))) for n observations. Put it over one
        // denominator, so that the subtraction is exact even if almost every value is the same.
        var n = first + second;
        var untied = Cube(n) - tieCubes;
        if (untied == UInt128.Zero)
        {
            // All the values are equal, so U can only be half the number of pairs.
            return 1.0;
        }

        // Twice the distance from the mean is a whole number. Divide it by twice the standard deviation.
        var pairs = first * second;
        var distance = doubledU - pairs;
        var doubledDeviation = Math.Sqrt((double)pairs * (double)untied / (3.0 * n * (n - 1.0)));
        var correction = continuityCorrection ? 1.0 : 0.0;
        return alternative switch
        {
            AlternativeHypothesis.Greater => Tail(distance, 1.0),
            AlternativeHypothesis.Less => Tail(-distance, 1.0),
            _ => Math.Min(1.0, Tail(Math.Abs(distance), 2.0)),
        };

        // Doubling a tail after it has rounded to zero would lose a p-value that a double can hold.
        double Tail(long above, double weight)
        {
            var z = (above - correction) / doubledDeviation;
            return z >= 0.0
                ? NormalFunctions.Tail(z, weight: weight)
                : weight * (1.0 - NormalFunctions.Tail(-z));
        }
    }

    private static UInt128 Cube(long count)
    {
        // This is t³ - t. It is below 2⁹⁶ for the observations of any two spans.
        var t = (UInt128)count;
        return (t - 1) * t * (t + 1);
    }

    /// <summary>What the test needs to know about the order of the values.</summary>
    private readonly record struct RankSummary(long DoubledU, UInt128 TieCubes, int TieCount)
    {
        /// <summary>Goes through two sorted samples together, from the lowest value to the highest.</summary>
        /// <param name="first">The first sample in order.</param>
        /// <param name="second">The second sample in order.</param>
        /// <param name="ties">Receives the number of observations with each distinct value, unless it is empty.</param>
        public static RankSummary Create<T>(ReadOnlySpan<T> first, ReadOnlySpan<T> second, Span<int> ties)
            where T : struct, INumber<T>
        {
            // Twice U is at most twice the number of pairs. For two spans of any length, that fits in a long.
            var doubledU = 0L;
            var tieCubes = UInt128.Zero;
            var tieCount = 0;

            for (int i = 0, j = 0; i < first.Length || j < second.Length;)
            {
                var value = j == second.Length || (i < first.Length && first[i] <= second[j]) ? first[i] : second[j];
                var endI = EndOfRun(first, i, value);
                var endJ = EndOfRun(second, j, value);

                // Each of these values of the first sample is above j of the second, and ties with those in the run.
                doubledU += (endI - i) * ((2L * j) + (endJ - j));
                var tied = (long)(endI - i) + (endJ - j);
                if (tied > 1)
                {
                    tieCubes += Cube(tied);
                }

                if (!ties.IsEmpty)
                {
                    ties[tieCount++] = (int)tied;
                }

                (i, j) = (endI, endJ);
            }

            return new RankSummary(doubledU, tieCubes, tieCount);
        }

        private static int EndOfRun<T>(ReadOnlySpan<T> sorted, int start, T value)
            where T : struct, INumber<T>
        {
            var end = start;
            while (end < sorted.Length && sorted[end] == value)
            {
                end++;
            }

            return end;
        }
    }
}
