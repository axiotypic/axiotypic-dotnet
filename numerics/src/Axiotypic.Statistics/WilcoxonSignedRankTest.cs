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
/// The Wilcoxon signed-rank test. It asks whether paired differences are symmetric about zero, from their signs and the
/// order of their sizes.
/// </summary>
/// <remarks>
/// <para>
/// The test leaves out the differences that are zero and ranks the sizes of the others, from 1 for the smallest. Equal
/// sizes share the average of their ranks. The test then adds up the ranks of the positive differences, and those of
/// the negative ones. The null hypothesis is that the differences are independent and that each comes from a
/// distribution that is symmetric about zero. Every size is then equally likely to have either sign, and the two sums
/// are near each other.
/// </para>
/// <para>
/// A small p-value is evidence against symmetry about zero. It is evidence that the median or the mean difference is
/// not zero only if you can assume that the differences are symmetric about some value. Without that assumption, the
/// test can give a small p-value although the median difference is zero. For independent samples, use
/// <see cref="MannWhitneyTest"/>.
/// </para>
/// <para>See <see href="https://doi.org/10.2307/3001968">Wilcoxon (1945)</see>.</para>
/// </remarks>
public static partial class WilcoxonSignedRankTest
{
    // The time of the exact calculation grows with the cube of the number of differences. The number of assignments
    // must also fit in a double, which would allow 1023.
    private const int LargestExactCount = 500;

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the samples separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>
    /// Tests whether the paired differences <c>x[i] − y[i]</c> are symmetric about zero. Each position must refer to
    /// the same subject in both samples.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Differences between integers and between <see cref="decimal"/> values are exact, whatever their size. Other types
    /// subtract as their own operator does, so a difference between two <see cref="double"/> values can round. Rounding
    /// can separate differences that should be equal: 0.3 − 0.2 is not the same <see cref="double"/> as 0.2 − 0.1. They
    /// then get ranks of their own in place of an average, which changes the rank sums and the p-value. For measurements
    /// with a fixed number of decimals, use <see cref="decimal"/>, or round the differences and pass them to
    /// <c>OneSample</c>.
    /// </para>
    /// <para>
    /// A difference between two finite floating-point values can be too large for their type. The test ranks its exact
    /// size. In a floating-point type of your own, it counts as infinite.
    /// </para>
    /// <para>
    /// <see cref="RankTestMethod.Exact"/> counts how many of the 2ⁿ ways to give the n differences a sign have a rank
    /// sum at least as extreme. It keeps differences of the same size as separate observations, so ties need no
    /// approximation. For up to 53 differences that are not zero, the p-value has no rounding error. Otherwise its
    /// relative error is below about 1e-13.
    /// </para>
    /// <para>
    /// The exact calculation takes at most 500 differences that are not zero. Beyond that,
    /// <see cref="RankTestMethod.Automatic"/> uses a normal approximation with the continuity correction, and a request
    /// for <see cref="RankTestMethod.Exact"/> throws. The approximation allows for ties. It is poor for only a few
    /// differences, and for very small p-values.
    /// </para>
    /// <para>
    /// A two-sided test doubles the smaller one-sided p-value, up to 1. If every difference is zero, both rank sums are
    /// zero and every p-value is 1. The test sorts copies in buffers rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </para>
    /// </remarks>
    /// <param name="x">The first value of each pair.</param>
    /// <param name="y">The second value of each pair, which the test subtracts from the first.</param>
    /// <param name="alternative">
    /// The alternative hypothesis. <see cref="AlternativeHypothesis.Greater"/> looks for larger values in
    /// <paramref name="x"/> than in <paramref name="y"/>, and <see cref="AlternativeHypothesis.Less"/> for smaller
    /// ones.
    /// </param>
    /// <param name="method">How to calculate the p-value.</param>
    /// <returns>
    /// The two rank sums, the p-value and the calculation that gave it. The sums and the p-value are NaN if a value is
    /// missing, or if both values of a pair are the same infinity. Any other infinite difference counts as the largest.
    /// </returns>
    /// <exception cref="EmptySequenceException">There are no pairs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative or the method is not a named one.</exception>
    /// <exception cref="NumericsArgumentException">
    /// The samples differ in length. Or the method is <see cref="RankTestMethod.Exact"/>, and more than 500 differences
    /// are not zero.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// int[] before = [10, 12, 9];
    /// int[] after = [11, 14, 12];
    /// var test = WilcoxonSignedRankTest.Paired(after, before);
    /// double gains = test.PositiveRankSum;  // 6, from the differences 1, 2 and 3
    /// double losses = test.NegativeRankSum; // 0
    /// double p = test.PValue;               // 1/4
    /// </code>
    /// Passing the later measurements first makes a gain positive. Two of the eight ways to choose three signs, all
    /// plus and all minus, are this extreme.
    /// </example>
    public static WilcoxonSignedRankTestResult Paired<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        RankInference.Validate(alternative, method);
        ValidateLengths(x.Length, y.Length);
        var (count, isMissing) = (0, false);
        for (var i = 0; i < x.Length; i++)
        {
            // Equal infinities have no difference. Like a missing value, they do not count toward the exact limit.
            var isEqual = x[i] == y[i];
            var isUndefined = T.IsNaN(x[i]) || T.IsNaN(y[i]) || (isEqual && !T.IsFinite(x[i]));
            isMissing |= isUndefined;
            count += isEqual || isUndefined ? 0 : 1;
        }

        method = ChooseMethod(count, method);
        if (isMissing)
        {
            return CreateMissingResult(alternative, method);
        }

        // Only the exact calculation needs the sizes of the ties.
        using var ties = new PooledBuffer<int>(method == RankTestMethod.Exact ? count : 0);
        var ranks = new SignedRanks(ties.Values);
        AddPairs(x, y, ref ranks);
        return CreateResult(ranks, alternative, method);
    }

    /// <summary>Tests paired observations from two rank-one tensors.</summary>
    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, AlternativeHypothesis, RankTestMethod)"/>
    /// <exception cref="OverflowException">
    /// A tensor has more than <see cref="int.MaxValue"/> values, whatever the method.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public static WilcoxonSignedRankTestResult Paired<T>(
        ReadOnlyTensorSpan<T> x,
        ReadOnlyTensorSpan<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        // A single stored value can stand for a long vector, so check the arguments before copying either sample.
        RankInference.Validate(alternative, method);
        ValidateLengths(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<T>(x);
        using var second = new TensorSample<T>(y);
        return Paired(first.Values, second.Values, alternative, method);
    }

    /// <inheritdoc cref="Paired{T}(ReadOnlySpan{T}, ReadOnlySpan{T}, AlternativeHypothesis, RankTestMethod)"/>
    /// <exception cref="ArgumentNullException">Either series is null.</exception>
    public static WilcoxonSignedRankTestResult Paired<T>(
        IReadOnlySeries<T> x,
        IReadOnlySeries<T> y,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Paired(x.AsReadOnlySpan(), y.AsReadOnlySpan(), alternative, method);
    }

    /// <summary>Tests whether differences that you have already calculated are symmetric about zero.</summary>
    /// <remarks>
    /// <para>
    /// To test for symmetry about another value, subtract that value first. Sizes tie only if they are exactly equal,
    /// so round calculated differences if tiny distinctions between them should not count.
    /// </para>
    /// <para>
    /// The p-value is exact for up to 500 differences that are not zero. <c>Paired</c> describes the exact calculation,
    /// the normal approximation and the two-sided rule. The test sorts a copy in a buffer rented from
    /// <see cref="ArrayPool{T}.Shared"/>.
    /// </para>
    /// </remarks>
    /// <param name="differences">The differences, in the units of the data.</param>
    /// <param name="alternative">
    /// The alternative hypothesis. <see cref="AlternativeHypothesis.Greater"/> looks for positive differences, and
    /// <see cref="AlternativeHypothesis.Less"/> for negative ones.
    /// </param>
    /// <param name="method">How to calculate the p-value.</param>
    /// <returns>
    /// The two rank sums, the p-value and the calculation that gave it. The sums and the p-value are NaN if a
    /// difference is missing. An infinite difference counts as the largest.
    /// </returns>
    /// <exception cref="EmptySequenceException">There are no differences.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative or the method is not a named one.</exception>
    /// <exception cref="NumericsArgumentException">
    /// The method is <see cref="RankTestMethod.Exact"/>, and more than 500 differences are not zero.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] differences = [0, 1, -1, 2];
    /// var test = WilcoxonSignedRankTest.OneSample(differences);
    /// double positive = test.PositiveRankSum; // 4.5, because 1 and -1 share ranks 1 and 2
    /// double negative = test.NegativeRankSum; // 1.5
    /// double p = test.PValue;                 // 3/4
    /// </code>
    /// The zero is left out, which leaves eight ways to choose the signs.
    /// </example>
    public static WilcoxonSignedRankTestResult OneSample<T>(
        ReadOnlySpan<T> differences,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        RankInference.Validate(alternative, method);
        if (differences.IsEmpty)
        {
            EmptySequenceException.Throw();
        }

        var (count, isMissing) = (0, false);
        foreach (var difference in differences)
        {
            var isUndefined = T.IsNaN(difference);
            isMissing |= isUndefined;
            count += isUndefined || T.IsZero(difference) ? 0 : 1;
        }

        method = ChooseMethod(count, method);
        if (isMissing)
        {
            return CreateMissingResult(alternative, method);
        }

        using var ties = new PooledBuffer<int>(method == RankTestMethod.Exact ? count : 0);
        using var buffer = new PooledBuffer<T>(differences.Length);
        differences.CopyTo(buffer.Values);
        var ranks = new SignedRanks(ties.Values);
        ranks.Add(buffer.Values);
        return CreateResult(ranks, alternative, method);
    }

    /// <summary>Tests differences from a rank-one tensor.</summary>
    /// <inheritdoc cref="OneSample{T}(ReadOnlySpan{T}, AlternativeHypothesis, RankTestMethod)"/>
    /// <exception cref="OverflowException">
    /// The tensor has more than <see cref="int.MaxValue"/> values, whatever the method.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public static WilcoxonSignedRankTestResult OneSample<T>(
        ReadOnlyTensorSpan<T> differences,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        RankInference.Validate(alternative, method);
        using var sample = new TensorSample<T>(differences);
        return OneSample(sample.Values, alternative, method);
    }

    /// <inheritdoc cref="OneSample{T}(ReadOnlySpan{T}, AlternativeHypothesis, RankTestMethod)"/>
    /// <exception cref="ArgumentNullException">The series is null.</exception>
    public static WilcoxonSignedRankTestResult OneSample<T>(
        IReadOnlySeries<T> differences,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        RankTestMethod method = RankTestMethod.Automatic)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(differences);
        return OneSample(differences.AsReadOnlySpan(), alternative, method);
    }

#pragma warning restore RS0026

    private static void ValidateLengths(int xLength, int yLength)
    {
        if (xLength != yLength)
        {
            NumericsArgumentException.Throw("Samples must be the same length.");
        }

        if (xLength == 0)
        {
            EmptySequenceException.Throw();
        }
    }

    /// <summary>Replaces <see cref="RankTestMethod.Automatic"/> with a calculation.</summary>
    /// <param name="count">The number of differences that are not zero.</param>
    /// <param name="method">The method that the caller asked for.</param>
    private static RankTestMethod ChooseMethod(int count, RankTestMethod method)
    {
        if (method == RankTestMethod.Exact && count > LargestExactCount)
        {
            throw new NumericsArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"An exact signed-rank test takes at most {LargestExactCount} differences that are not zero. Here there are {count}. Use Automatic or a normal approximation."),
                nameof(method));
        }

        return method != RankTestMethod.Automatic ? method
            : count <= LargestExactCount ? RankTestMethod.Exact
            : RankTestMethod.NormalWithContinuityCorrection;
    }

    private static WilcoxonSignedRankTestResult CreateMissingResult(
        AlternativeHypothesis alternative, RankTestMethod method) => new()
        {
            PositiveRankSum = double.NaN,
            NegativeRankSum = double.NaN,
            PValue = double.NaN,
            Alternative = alternative,
            Method = method,
        };

    private static WilcoxonSignedRankTestResult CreateResult(
        in SignedRanks ranks, AlternativeHypothesis alternative, RankTestMethod method) => new()
        {
            PositiveRankSum = 0.5 * ranks.DoubledPositive,
            NegativeRankSum = 0.5 * ranks.DoubledNegative,
            PValue = method == RankTestMethod.Exact
                ? GetExactPValue(ranks.Ties, ranks, alternative)
                : GetNormalPValue(ranks.DoubledPositive, ranks.DoubledNegative, ranks.Count, ranks.TieCubes, alternative,
                    method == RankTestMethod.NormalWithContinuityCorrection),
            Alternative = alternative,
            Method = method,
        };

    /// <summary>Gets the p-value from a normal distribution with the mean and variance of a rank sum, given the ties.</summary>
    /// <param name="doubledPositive">Twice the sum of the positive ranks.</param>
    /// <param name="doubledNegative">Twice the sum of the negative ranks.</param>
    /// <param name="count">The number of differences that are not zero.</param>
    /// <param name="tieCubes">The sum of t³ − t over the distinct sizes, where t differences have the size.</param>
    /// <param name="alternative">The direction to test.</param>
    /// <param name="continuityCorrection">Whether to start the tail half a unit earlier.</param>
    internal static double GetNormalPValue(long doubledPositive, long doubledNegative, int count, UInt128 tieCubes,
        AlternativeHypothesis alternative, bool continuityCorrection)
    {
        if (count == 0)
        {
            // Both sums can only be zero.
            return 1.0;
        }

        // The mean is half the total of both sums, so the distance from it is half the difference between them. Count
        // in quarters, in which the distance is a whole number. The variance is n(n + 1)(2n + 1) / 24 - tieCubes / 48,
        // and 16 times as much in quarters squared. Even if all the sizes are equal, it is above zero.
        var n = (UInt128)(uint)count;
        var tripledVariance = (2 * n * (n + 1) * ((2 * n) + 1)) - tieCubes;
        return RankInference.GetNormalPValue(
            doubledPositive - doubledNegative, Math.Sqrt((double)tripledVariance / 3.0), continuityCorrection ? 2.0 : 0.0,
            alternative);
    }

    /// <summary>Subtracts each pair and ranks the differences.</summary>
    private static void AddPairs<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, ref SignedRanks ranks)
        where T : struct, INumber<T>
    {
        if (ExactUnits<T>.IsIntegerType)
        {
            // An unsigned type cannot hold a negative difference, and a signed one can overflow.
            if (FitInInt128(x) && FitInInt128(y))
            {
                AddConvertedPairs(x, y, Int128.CreateChecked, ref ranks);
            }
            else
            {
                AddConvertedPairs<T, BigInteger>(
                    x, y, ExactUnits<T>.IsExact ? BigInteger.CreateChecked : ReadBits, ref ranks);
            }

            return;
        }

        if (typeof(T) == typeof(decimal))
        {
            // A decimal rounds a difference that needs more than its 28 or 29 digits, and throws if it is too large.
            if (CountsFitInInt128(x) && CountsFitInInt128(y))
            {
                AddConvertedPairs(x, y, CountDecimal, ref ranks);
            }
            else
            {
                AddConvertedPairs(x, y, new ExactUnits<T>([]).Count, ref ranks);
            }

            return;
        }

        using var buffer = new PooledBuffer<T>(x.Length);
        var differences = buffer.Values;
        var overflowCount = 0;
        for (var i = 0; i < differences.Length; i++)
        {
            differences[i] = x[i] - y[i];
            overflowCount += Overflows(x[i], y[i], differences[i]) ? 1 : 0;
        }

        if (overflowCount == 0)
        {
            ranks.Add(differences);
            return;
        }

        // A difference that overflows is larger than any that does not, and smaller than an infinite one. Rank the
        // three groups in that order. Keep the second exact, because rounding can make two of its sizes equal.
        ranks.Add(differences[..CopyDifferences(x, y, differences, areFinite: true)]);

        using var overflowed = new PooledBuffer<T>(2 * overflowCount);
        var first = overflowed.Values[..overflowCount];
        var second = overflowed.Values[overflowCount..];
        var size = 0;
        for (var i = 0; i < x.Length; i++)
        {
            if (Overflows(x[i], y[i], x[i] - y[i]))
            {
                (first[size], second[size]) = (x[i], y[i]);
                size++;
            }
        }

        AddConvertedPairs(first, second, new ExactUnits<T>(overflowed.Values).Count, ref ranks);
        ranks.Add(differences[..CopyDifferences(x, y, differences, areFinite: false)]);

        static int CopyDifferences(ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> differences, bool areFinite)
        {
            var size = 0;
            for (var i = 0; i < x.Length; i++)
            {
                var difference = x[i] - y[i];
                if (T.IsFinite(difference) == areFinite && !Overflows(x[i], y[i], difference))
                {
                    differences[size++] = difference;
                }
            }

            return size;
        }

        // The caller's own type may have no exact conversion. Its overflow then counts as infinite.
        static bool Overflows(T first, T second, T difference) =>
            ExactUnits<T>.IsExact && !T.IsFinite(difference) && T.IsFinite(first) && T.IsFinite(second);
    }

    private static void AddConvertedPairs<T, TWide>(
        ReadOnlySpan<T> x, ReadOnlySpan<T> y, Func<T, TWide> convert, ref SignedRanks ranks)
        where T : struct, INumber<T>
        where TWide : struct, INumber<TWide>
    {
        using var buffer = new PooledBuffer<TWide>(x.Length);
        var differences = buffer.Values;
        for (var i = 0; i < differences.Length; i++)
        {
            differences[i] = convert(x[i]) - convert(y[i]);
        }

        ranks.Add(differences);
    }

    /// <summary>Gets whether the difference between any two of these integers fits in an <see cref="Int128"/>.</summary>
    private static bool FitInInt128<T>(ReadOnlySpan<T> values)
        where T : struct, INumber<T>
    {
        var limit = Int128.MaxValue / 2;
        foreach (var value in values)
        {
            if (!INumberConversion<T>.ToSaturating(value, out Int128 converted) || converted < -limit || converted > limit)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gets whether the difference between any two of these <see cref="decimal"/> values fits in an
    /// <see cref="Int128"/>, in units of 1e-28. Sorting a <see cref="BigInteger"/> takes about ten times as long.
    /// </summary>
    private static bool CountsFitInInt128<T>(ReadOnlySpan<T> values)
        where T : struct, INumber<T>
    {
        // The largest Int128 is about 1.7e38.
        const decimal Limit = 8e9m;
        foreach (var value in values)
        {
            if (Math.Abs(decimal.CreateChecked(value)) > Limit)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads a <see cref="decimal"/> as a whole number of units of 1e-28, the smallest that it can hold.</summary>
    private static Int128 CountDecimal<T>(T value)
        where T : struct, INumber<T>
    {
        const decimal PerOne = 1e28m;
        var number = decimal.CreateChecked(value);
        var whole = decimal.Truncate(number);
        return ((Int128)whole * (Int128)PerOne) + (Int128)((number - whole) * PerOne);
    }

    /// <summary>
    /// Reads an integer one bit at a time. The caller's own type may convert to none of the wide integers, but every
    /// integer type can halve a value.
    /// </summary>
    private static BigInteger ReadBits<T>(T value)
        where T : struct, INumber<T>
    {
        var two = T.One + T.One;
        var isNegative = T.IsNegative(value);
        var size = BigInteger.Zero;
        for (var bit = BigInteger.One; !T.IsZero(value); bit <<= 1)
        {
            size += T.IsOddInteger(value) ? bit : BigInteger.Zero;
            value /= two;
        }

        return isNegative ? -size : size;
    }

    /// <summary>Adds up the ranks of the sizes of differences.</summary>
    /// <param name="ties">
    /// Receives the number of differences of each size, from the smallest size to the largest, unless it is empty.
    /// </param>
    private ref struct SignedRanks(Span<int> ties)
    {
        private readonly Span<int> _ties = ties;
        private int _tieCount;

        // Twice a rank is a whole number. Twice both sums is n(n + 1), which fits in a long for a span of any length.
        public long DoubledPositive { get; private set; }

        public long DoubledNegative { get; private set; }

        /// <summary>Gets the sum of t³ − t over the distinct sizes, where t differences have the size.</summary>
        public UInt128 TieCubes { get; private set; }

        /// <summary>Gets the number of differences that are not zero.</summary>
        public int Count { get; private set; }

        public readonly ReadOnlySpan<int> Ties => _ties[.._tieCount];

        /// <summary>Ranks more differences, which are all larger in size than those before. This sorts them.</summary>
        public void Add<T>(Span<T> differences)
            where T : struct, INumber<T>
        {
            differences.Sort();

            // Go out from zero in both directions. The sizes grow toward either end.
            var negative = 0;
            while (negative < differences.Length && T.IsNegative(differences[negative]) && !T.IsZero(differences[negative]))
            {
                negative++;
            }

            var positive = negative;
            negative--;
            while (positive < differences.Length && T.IsZero(differences[positive]))
            {
                positive++;
            }

            while (negative >= 0 || positive < differences.Length)
            {
                // Adding values of opposite signs cannot overflow, but the smallest integer has no absolute value. Two
                // infinities add up to NaN, and they tie.
                var order = negative < 0 ? -1
                    : positive == differences.Length ? 1
                    : Sign(differences[negative] + differences[positive]);
                var (negatives, positives) = (0, 0);
                if (order >= 0)
                {
                    var value = differences[negative];
                    for (; negative >= 0 && differences[negative] == value; negative--)
                    {
                        negatives++;
                    }
                }

                if (order <= 0)
                {
                    var value = differences[positive];
                    for (; positive < differences.Length && differences[positive] == value; positive++)
                    {
                        positives++;
                    }
                }

                AddSize(negatives, positives);
            }

            static int Sign(T sum) => sum < T.Zero ? -1 : sum > T.Zero ? 1 : 0;
        }

        private void AddSize(int negatives, int positives)
        {
            var tied = negatives + positives;
            var doubledRank = (2L * Count) + tied + 1;
            DoubledNegative += negatives * doubledRank;
            DoubledPositive += positives * doubledRank;
            Count += tied;
            TieCubes += Stats.GetCubeLessItself(tied);
            if (!_ties.IsEmpty)
            {
                _ties[_tieCount++] = tied;
            }
        }
    }
}
