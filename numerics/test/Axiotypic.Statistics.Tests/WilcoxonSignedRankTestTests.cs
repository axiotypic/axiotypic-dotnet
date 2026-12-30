// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class WilcoxonSignedRankTestTests
{
    // The exact calculation adds up to half a million counts, each rounded to 53 bits.
    private const double ExactTolerance = 1e-12;

    // A rounding error in the standardized distance changes a small probability by many times as much.
    private const double ApproximateTolerance = 1e-11;

    private const RankTestMethod Corrected = RankTestMethod.NormalWithContinuityCorrection;

    private const RankTestMethod Uncorrected = RankTestMethod.NormalWithoutContinuityCorrection;

    private static readonly AlternativeHypothesis[] s_alternatives =
        [AlternativeHypothesis.Greater, AlternativeHypothesis.Less, AlternativeHypothesis.TwoSided];

    private static readonly JsonElement s_reference = ReferenceFile.Load("signed_rank.json").GetProperty("cases");

    public static TheoryData<string> References => ReferenceFile.Names(s_reference);

    [Fact]
    public void ThreePositiveDifferencesMatchTheHandCalculation()
    {
        // Two of the eight ways to choose the signs, all positive and all negative, are this far from the middle.
        var test = WilcoxonSignedRankTest.Differences<double>([1, 2, 3]);
        Assert.Equal((6.0, 0.0), (test.PositiveRankSum, test.NegativeRankSum));
        Assert.Equal(0.25, test.PValue);
        Assert.Equal(3, test.NonzeroCount);
        Assert.Equal(RankTestMethod.Exact, test.Method);
        Assert.Equal(AlternativeHypothesis.TwoSided, test.Alternative);
    }

    [Fact]
    public void AZeroIsDroppedAndEqualSizesShareTheirRank()
    {
        // The ranks are 1.5, 1.5 and 3. The sums of the eight ways are 0, 1.5 twice, 3 twice, 4.5 twice and 6.
        double[] differences = [0, 1, -1, 2];
        var test = WilcoxonSignedRankTest.Differences(differences, AlternativeHypothesis.Greater);
        Assert.Equal((4.5, 1.5), (test.PositiveRankSum, test.NegativeRankSum));
        Assert.Equal(3, test.NonzeroCount);
        Assert.Equal(3.0 / 8, test.PValue);
        Assert.Equal(7.0 / 8, WilcoxonSignedRankTest.Differences(differences, AlternativeHypothesis.Less).PValue);
        Assert.Equal(6.0 / 8, WilcoxonSignedRankTest.Differences(differences).PValue);
        Assert.Equal([0, 1, -1, 2], differences);
    }

    [Fact]
    public void SmallCasesMatchAListOfAllSigns()
    {
        // Every list of one to six sizes from 0 to 3, with signs that vary with the list.
        for (var count = 1; count <= 6; count++)
        {
            for (var code = 0; code < 1 << (2 * count); code++)
            {
                var differences = Enumerable.Range(0, count)
                    .Select(i => ((code >> (2 * i)) & 3) * (((code >> i) & 1) == 0 ? 1 : -1)).ToArray();
                var kept = differences.Where(d => d != 0).ToArray();

                // Twice the mean ranks.
                var ranks = kept.Select(d => (2 * kept.Count(e => Math.Abs(e) < Math.Abs(d)))
                    + kept.Count(e => Math.Abs(e) == Math.Abs(d)) + 1).ToArray();
                var observed = ranks.Zip(kept).Where(p => p.Second > 0).Sum(p => p.First);
                var sums = Enumerable.Range(0, 1 << kept.Length)
                    .Select(signs => ranks.Where((_, i) => ((signs >> i) & 1) == 1).Sum()).ToArray();
                var middle = ranks.Sum() / 2.0;
                double[] expected =
                [
                    sums.Count(s => s >= observed), sums.Count(s => s <= observed),
                    sums.Count(s => Math.Abs(s - middle) >= Math.Abs(observed - middle)),
                ];

                foreach (var (alternative, ways) in s_alternatives.Zip(expected))
                {
                    var test = WilcoxonSignedRankTest.Differences<int>(differences, alternative);
                    Assert.Equal(ways / sums.Length, test.PValue);
                    Assert.Equal(observed / 2.0, test.PositiveRankSum);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(References))]
    public void EveryReferenceMatches(string name)
    {
        var entry = s_reference.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        var differences = ReferenceFile.Doubles(entry.GetProperty("differences"));

        foreach (var (alternative, key) in s_alternatives.Zip(["greater", "less", "two-sided"]))
        {
            var exact = WilcoxonSignedRankTest.Differences(differences, alternative, RankTestMethod.Exact);
            AssertClose(entry.GetProperty("exact").GetProperty(key).GetDouble(), exact.PValue, ExactTolerance);
            Assert.Equal(RankTestMethod.Exact, exact.Method);
            Assert.Equal(entry.GetProperty("nonzeroCount").GetInt32(), exact.NonzeroCount);
            Assert.Equal(entry.GetProperty("positiveRankSum").GetDouble(), exact.PositiveRankSum);
            Assert.Equal(entry.GetProperty("negativeRankSum").GetDouble(), exact.NegativeRankSum);

            foreach (var isCorrected in new[] { true, false })
            {
                var test = WilcoxonSignedRankTest.Differences(
                    differences, alternative, isCorrected ? Corrected : Uncorrected);
                var expected = entry.GetProperty(isCorrected ? "corrected" : "uncorrected").GetProperty(key).GetDouble();
                AssertClose(expected, test.PValue, ApproximateTolerance);
                Assert.Equal(isCorrected ? Corrected : Uncorrected, test.Method);
            }
        }
    }

    [Fact]
    public void AutomaticIsExactForUpToTwoHundredDifferencesThatAreNotZero()
    {
        double[] zeros = [0, 0, 0];
        double[] most = [.. zeros, .. Enumerable.Range(1, 200).Select(i => i % 5 < 2 ? -i : i)];
        var small = WilcoxonSignedRankTest.Differences(most);
        Assert.Equal(RankTestMethod.Exact, small.Method);
        Assert.Equal(WilcoxonSignedRankTest.Differences(most, method: RankTestMethod.Exact), small);

        double[] more = [.. most, 201];
        var large = WilcoxonSignedRankTest.Differences(more);
        Assert.Equal(Corrected, large.Method);
        Assert.Equal(WilcoxonSignedRankTest.Differences(more, method: Corrected), large);

        // Near 0.01 the two methods nearly agree at the change. A continuity correction is the default.
        Assert.InRange(large.PValue, 0.005, 0.02);
        AssertClose(WilcoxonSignedRankTest.Differences(more, method: RankTestMethod.Exact).PValue, large.PValue, 0.05);
        Assert.True(WilcoxonSignedRankTest.Differences(more, method: Uncorrected).PValue < large.PValue);
    }

    [Fact]
    public void WithEqualSizesTheTestCountsPositiveSigns()
    {
        // Every rank is 151, so the sum depends only on how many of the 301 fair signs are positive.
        double[] differences = [.. Enumerable.Repeat(2.5, 173), .. Enumerable.Repeat(-2.5, 128)];
        var exact = WilcoxonSignedRankTest.Differences(differences, method: RankTestMethod.Exact);
        Assert.Equal(173 * 151.0, exact.PositiveRankSum);
        AssertClose(2.0 * new BinomialDistribution(301, 0.5).CumulativeProbability(128), exact.PValue, ExactTolerance);

        // The steps between the sums are 151 units, so the normal approximation is poor.
        var approximate = WilcoxonSignedRankTest.Differences(differences);
        Assert.Equal(Corrected, approximate.Method);
        Assert.InRange(exact.PValue, 0.005, 0.02);
        Assert.InRange(approximate.PValue / exact.PValue, 0.8, 0.95);
    }

    [Fact]
    public void AnExactCalculationThatIsTooLargeIsRefused()
    {
        double[] most = [0, .. Enumerable.Range(1, 1000)];
        var test = WilcoxonSignedRankTest.Differences(most, AlternativeHypothesis.Greater, RankTestMethod.Exact);
        Assert.Equal(Math.ScaleB(1.0, -1000), test.PValue);
        Assert.Equal(1.0, WilcoxonSignedRankTest.Differences(most, AlternativeHypothesis.Less, RankTestMethod.Exact).PValue);

        double[] tooMany = [.. most, 1001];
        Assert.Throws<NumericsArgumentException>(
            "method", () => WilcoxonSignedRankTest.Differences(tooMany, method: RankTestMethod.Exact));
    }

    [Fact]
    public void ExchangingTheSamplesExchangesTheOneSidedTests()
    {
        double[] x = [10, 12, 9, 11, 14, 10, 8];
        double[] y = [11, 15, 9, 16, 12, 14, 11];

        foreach (var method in new[] { RankTestMethod.Exact, Corrected, Uncorrected })
        {
            var greater = WilcoxonSignedRankTest.Paired(x, y, AlternativeHypothesis.Greater, method);
            var less = WilcoxonSignedRankTest.Paired(y, x, AlternativeHypothesis.Less, method);
            Assert.Equal(greater.PValue, less.PValue);
            Assert.Equal(greater.PositiveRankSum, less.NegativeRankSum);
            Assert.NotEqual(greater.PValue, WilcoxonSignedRankTest.Paired(y, x, AlternativeHypothesis.Greater, method).PValue);
            Assert.Equal(
                WilcoxonSignedRankTest.Paired(x, y, method: method).PValue,
                WilcoxonSignedRankTest.Paired(y, x, method: method).PValue);
        }
    }

    [Fact]
    public void PairsSubtractTheSecondValueFromTheFirst()
    {
        double[] before = [10, 12, 9, 11, 14, 10];
        double[] after = [11, 15, 9, 16, 12, 14];
        var test = WilcoxonSignedRankTest.Paired(after, before);
        Assert.Equal((13.0, 2.0), (test.PositiveRankSum, test.NegativeRankSum));
        Assert.Equal(6.0 / 32, test.PValue);
        Assert.Equal(WilcoxonSignedRankTest.Differences<double>([1, 3, 0, 5, -2, 4]), test);
    }

    [Fact]
    public void DecimalsKeepTiesThatDoublesLose()
    {
        // Every difference is 0.3 in size. As doubles, these four differences have three sizes.
        decimal[] x = [0.5m, 0.1m, 0.7m, 0.4m];
        decimal[] y = [0.2m, -0.2m, 1.0m, 0.1m];
        var test = WilcoxonSignedRankTest.Paired(x, y);
        Assert.Equal((7.5, 2.5), (test.PositiveRankSum, test.NegativeRankSum));

        var rounded = WilcoxonSignedRankTest.Paired(
            Array.ConvertAll(x, v => (double)v), Array.ConvertAll(y, v => (double)v));
        Assert.NotEqual(test.PositiveRankSum, rounded.PositiveRankSum);
    }

    [Fact]
    public void LargeAndUnsignedNumbersKeepTheirDifferences()
    {
        // As doubles, the values of each pair would be equal.
        const long Large = 1L << 60;
        long[] x = [Large + 1, Large + 3, Large];
        long[] y = [Large, Large + 1, Large + 3];
        var expected = WilcoxonSignedRankTest.Differences<int>([1, 2, -3]);
        Assert.Equal(expected, WilcoxonSignedRankTest.Paired(x, y));
        Assert.Equal(expected, WilcoxonSignedRankTest.Paired<uint, uint>([1, 2, 0], [0, 0, 3]));
        Assert.Equal(expected, WilcoxonSignedRankTest.Paired<int, double>([1, 2, 0], [0, 0, 3]));
        Assert.Equal(
            expected, WilcoxonSignedRankTest.Paired<BigInteger, BigInteger>([.. x.Select(v => (BigInteger)v)], [.. y.Select(v => (BigInteger)v)]));
        Assert.Equal((0.0, 3.0), Sums(WilcoxonSignedRankTest.Differences<int>([int.MinValue, -1])));

        // The first two differences are too large for a double, and their halves are not. Their ranks are 3, 2 and 1.
        double[] high = [double.MaxValue, -1e308, 1];
        double[] low = [-1e308, 1.7e308, 0];
        Assert.Equal((4.0, 2.0), Sums(WilcoxonSignedRankTest.Paired(high, low)));

        static (double, double) Sums(WilcoxonSignedRankTestResult test) => (test.PositiveRankSum, test.NegativeRankSum);
    }

    [Fact]
    public void ADifferenceThatNoDoubleCanHoldIsRefused()
    {
        // An earlier call must not leave numbers that this one ranks.
        BigInteger[] x = [BigInteger.Pow(10, 400), 1, 1, 1, 1, 1];
        BigInteger[] y = [0, 2, 3, 4, 5, 6];
        Assert.Equal(1.0 / 32, WilcoxonSignedRankTest.Differences<double>([1, 1, 1, 1, 1, 1]).PValue);
        Assert.Throws<NumericsArgumentException>("x", () => WilcoxonSignedRankTest.Paired(x, y));

        Complex[] complex = [new(1, 1), 1, 1, 1, 1, 1];
        Assert.Throws<NumericsArgumentException>(
            "x", () => WilcoxonSignedRankTest.Paired<Complex, Complex>(complex, [0, 2, 3, 4, 5, 6]));
        Assert.Throws<NumericsArgumentException>("differences", () => WilcoxonSignedRankTest.Differences<Complex>(complex));
    }

    [Fact]
    public void DifferencesThatOverflowRankAboveTheOthers()
    {
        // Two differences are too large for a double. The smallest is the smallest double, which has no half.
        double[] x = [double.MaxValue, 0, 0, 1e308, 0];
        double[] y = [-double.MaxValue, double.Epsilon, 2 * double.Epsilon, -1e308, 1.5e308];
        var test = WilcoxonSignedRankTest.Paired(x, y);
        Assert.Equal((9.0, 6.0, 5), (test.PositiveRankSum, test.NegativeRankSum, test.NonzeroCount));

        // Whole numbers of any size subtract in another way. The largest double is about 1.8 × 10³⁰⁸.
        BigInteger[] large = [3 * BigInteger.Pow(10, 308), 0, 0];
        test = WilcoxonSignedRankTest.Paired<BigInteger, BigInteger>(large, [0, 1, 15 * BigInteger.Pow(10, 307)]);
        Assert.Equal((3.0, 3.0, 3), (test.PositiveRankSum, test.NegativeRankSum, test.NonzeroCount));
    }

    [Fact]
    public void TwoTypesSubtractBeforeTheyRound()
    {
        // Both differences have a size of 2⁵³. As a double, the first value would already have lost its last unit.
        const long Large = 1L << 53;
        var test = WilcoxonSignedRankTest.Paired<long, int>([Large + 1, -Large], [1, 0]);
        Assert.Equal((1.5, 1.5), (test.PositiveRankSum, test.NegativeRankSum));
    }

    [Fact]
    public void RankSumsCanBeLargerThanAnInt32()
    {
        // The even numbers up to 50,000 add up to 25,000 × 25,001.
        var differences = Enumerable.Range(1, 50_000).Select(i => i % 2 == 0 ? i : -i).ToArray();
        var test = WilcoxonSignedRankTest.Differences<int>(differences);
        Assert.Equal((625_025_000.0, 625_000_000.0), (test.PositiveRankSum, test.NegativeRankSum));

        // The sum is 12,500 below its mean. The variance is n (n + 1) (2 n + 1) / 24.
        var deviation = Math.Sqrt(50_000.0 * 50_001 * 100_001 / 24);
        AssertClose(2 * new NormalDistribution(0, 1).CumulativeProbability(-12_499.5 / deviation), test.PValue, 1e-11);

        var all = WilcoxonSignedRankTest.Differences<int>(Array.ConvertAll(differences, Math.Abs));
        Assert.Equal((1_250_025_000.0, 0.0), (all.PositiveRankSum, all.NegativeRankSum));
    }

    [Fact]
    public void SeriesAndTensorsGiveTheSameResult()
    {
        double[] x = [4, 9, 1, 7];
        double[] y = [3, 11, 1, 2];
        double[] differences = [1, -2, 0, 5];

        // Neither argument is the default, and each changes the p-value.
        const AlternativeHypothesis Greater = AlternativeHypothesis.Greater;
        var expected = WilcoxonSignedRankTest.Paired(x, y, Greater, Uncorrected);
        Assert.NotEqual(WilcoxonSignedRankTest.Paired(x, y).PValue, expected.PValue);
        Assert.NotEqual(WilcoxonSignedRankTest.Paired(x, y, Greater).PValue, expected.PValue);
        Assert.Equal((Greater, Uncorrected), (expected.Alternative, expected.Method));

        Assert.Equal(expected, WilcoxonSignedRankTest.Paired(Series.Create(x), Series.Create(y), Greater, Uncorrected));
        Assert.Equal(
            expected,
            WilcoxonSignedRankTest.Paired(
                new ReadOnlyTensorSpan<double>(x), new ReadOnlyTensorSpan<double>(y), Greater, Uncorrected));
        Assert.Equal(expected, WilcoxonSignedRankTest.Differences(differences, Greater, Uncorrected));
        Assert.Equal(expected, WilcoxonSignedRankTest.Differences(Series.Create(differences), Greater, Uncorrected));
        Assert.Equal(
            expected,
            WilcoxonSignedRankTest.Differences(new ReadOnlyTensorSpan<double>(differences), Greater, Uncorrected));
    }

    [Fact]
    public void WithOnlyZerosEveryPValueIsOne()
    {
        foreach (var alternative in s_alternatives)
        {
            var automatic = WilcoxonSignedRankTest.Differences<double>([0.0, -0.0], alternative);
            Assert.Equal((0.0, 0.0, 0), (automatic.PositiveRankSum, automatic.NegativeRankSum, automatic.NonzeroCount));
            Assert.Equal(RankTestMethod.Exact, automatic.Method);

            foreach (var method in Enum.GetValues<RankTestMethod>())
            {
                Assert.Equal(1.0, WilcoxonSignedRankTest.Paired<int, int>([3, 4], [3, 4], alternative, method).PValue);
            }
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AValueThatIsNotFiniteIsRefused(double value)
    {
        Assert.Throws<NumericsArgumentException>(
            "differences", () => WilcoxonSignedRankTest.Differences<double>([1, value]));
        Assert.Throws<NumericsArgumentException>("x", () => WilcoxonSignedRankTest.Paired<double, double>([1, value], [1, 2]));
        Assert.Throws<NumericsArgumentException>("y", () => WilcoxonSignedRankTest.Paired<double, double>([1, 2], [1, value]));
    }

    [Fact]
    public void InputThatTheTestCannotTakeIsRefused()
    {
        Assert.Throws<NumericsArgumentException>("y", () => WilcoxonSignedRankTest.Paired<double, double>([1, 2], [1]));
        Assert.Throws<NumericsArgumentException>("x", () => WilcoxonSignedRankTest.Paired<double, double>([], []));
        Assert.Throws<NumericsArgumentException>("differences", () => WilcoxonSignedRankTest.Differences<double>([]));
        Assert.Throws<NumericsArgumentException>(
            "differences", () => WilcoxonSignedRankTest.Differences<BigInteger>([BigInteger.Pow(10, 400)]));
        Assert.Throws<ArgumentOutOfRangeException>(
            "alternative", () => WilcoxonSignedRankTest.Differences<double>([1], (AlternativeHypothesis)3));
        Assert.Throws<ArgumentOutOfRangeException>(
            "method", () => WilcoxonSignedRankTest.Differences<double>([1], method: (RankTestMethod)4));

        IReadOnlySeries<double> missing = null!;
        Assert.Throws<ArgumentNullException>("differences", () => WilcoxonSignedRankTest.Differences(missing));
        Assert.Throws<ArgumentNullException>("x", () => WilcoxonSignedRankTest.Paired(missing, Series.Create([1.0])));
        Assert.Throws<ArgumentNullException>("y", () => WilcoxonSignedRankTest.Paired(Series.Create([1.0]), missing));
    }

    private static void AssertClose(double expected, double actual, double tolerance)
    {
        Assert.True(expected > 0.0);
        Assert.True(
            Math.Abs(actual - expected) <= tolerance * expected,
            FormattableString.Invariant($"Expected {expected:R}, got {actual:R}."));
    }
}
