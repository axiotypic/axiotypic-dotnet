// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class WilcoxonSignedRankTestTests
{
    private static readonly AlternativeHypothesis[] s_alternatives =
        [AlternativeHypothesis.TwoSided, AlternativeHypothesis.Greater, AlternativeHypothesis.Less];

    private static readonly RankTestMethod[] s_methods =
    [
        RankTestMethod.Automatic, RankTestMethod.Exact, RankTestMethod.NormalWithContinuityCorrection,
        RankTestMethod.NormalWithoutContinuityCorrection,
    ];

    [Fact]
    public void ThreeGains_CountTwoOfEightAssignments()
    {
        int[] before = [10, 12, 9];
        int[] after = [11, 14, 12];
        var test = WilcoxonSignedRankTest.Paired<int>(after, before);

        Assert.Equal((6.0, 0.0), (test.PositiveRankSum, test.NegativeRankSum));
        Assert.Equal(0.25, test.PValue);
        Assert.Equal(AlternativeHypothesis.TwoSided, test.Alternative);
        Assert.Equal(RankTestMethod.Exact, test.Method);
        Assert.Equal(test, WilcoxonSignedRankTest.OneSample<int>([1, 2, 3]));

        // The first sample has the larger values, so this is the direction of the evidence.
        Assert.Equal(0.125, WilcoxonSignedRankTest.Paired<int>(after, before, AlternativeHypothesis.Greater).PValue);
        Assert.Equal(1.0, WilcoxonSignedRankTest.Paired<int>(after, before, AlternativeHypothesis.Less).PValue);
    }

    [Fact]
    public void AZero_IsDroppedAndATieKeepsBothAssignments()
    {
        // Without the zero, the sizes 1, 1 and 2 have ranks 1.5, 1.5 and 3. Give each a sign in every way.
        double[] ranks = [1.5, 1.5, 3];
        var sums = Enumerable.Range(0, 8).Select(signs => ranks.Where((_, i) => (signs >> i & 1) == 1).Sum()).ToArray();
        Assert.Equal([0, 1.5, 1.5, 3, 3, 4.5, 4.5, 6], sums.Order());

        int[] differences = [0, 1, -1, 2];
        var test = WilcoxonSignedRankTest.OneSample<int>(differences);
        Assert.Equal((4.5, 1.5), (test.PositiveRankSum, test.NegativeRankSum));
        Assert.Equal(RankTestMethod.Exact, test.Method);
        Assert.Equal(6.0 / 8, test.PValue);
        Assert.Equal(sums.Count(sum => sum >= 4.5) / 8.0, GetPValue(AlternativeHypothesis.Greater));
        Assert.Equal(sums.Count(sum => sum <= 4.5) / 8.0, GetPValue(AlternativeHypothesis.Less));

        double GetPValue(AlternativeHypothesis alternative) =>
            WilcoxonSignedRankTest.OneSample<int>(differences, alternative).PValue;
    }

    [Fact]
    public void EverySmallPatternOfTies_MatchesAListOfAllAssignments()
    {
        var checkedSamples = 0;
        for (var n = 1; n <= 7; n++)
        {
            // A set bit says that a size is larger than the one before it. Otherwise the two are equal.
            for (var steps = 0; steps < 1 << (n - 1); steps++)
            {
                var sizes = new int[n];
                sizes[0] = 1;
                for (var i = 1; i < n; i++)
                {
                    sizes[i] = sizes[i - 1] + ((steps >> (i - 1)) & 1);
                }

                var assignments = Enumerable.Range(0, 1 << n)
                    .Select(signs => sizes.Select((size, i) => (signs >> i & 1) == 1 ? size : -size).ToArray()).ToArray();
                var doubled = assignments.Select(CountPositiveSums).ToArray();
                for (var i = 0; i < assignments.Length; i++)
                {
                    Check([.. assignments[i], 0], doubled[i], doubled);
                    checkedSamples++;
                }
            }
        }

        // There are 2^(n - 1) patterns of ties and 2^n ways to choose the signs.
        Assert.Equal(Enumerable.Range(1, 7).Sum(n => 1 << ((2 * n) - 1)), checkedSamples);

        // The sum of the positive ranks is also the number of pairs, each difference with itself and with every later
        // one, that have a positive sum. A sum of zero counts as half. This needs no ranks.
        static int CountPositiveSums(int[] differences) =>
            differences.Select((d, i) => differences.Skip(i).Sum(other => 1 + Math.Sign(d + other))).Sum();

        static void Check(int[] differences, int observed, int[] doubled)
        {
            var all = (double)doubled.Length;
            var less = doubled.Count(w => w <= observed) / all;
            var greater = doubled.Count(w => w >= observed) / all;
            double[] expected = [Math.Min(1.0, 2.0 * Math.Min(less, greater)), greater, less];
            var n = differences.Length - 1;
            var tests = s_alternatives.Select(a => WilcoxonSignedRankTest.OneSample<int>(differences, a)).ToArray();
            int[] negated = [.. differences.Select(d => -d)];
            var opposite = s_alternatives.Select(a => WilcoxonSignedRankTest.OneSample<int>(negated, a)).ToArray();

            Assert.All(tests, t => Assert.Equal(observed / 2.0, t.PositiveRankSum));
            Assert.All(tests, t => Assert.Equal(((n * (n + 1)) - observed) / 2.0, t.NegativeRankSum));
            Assert.All(tests, t => Assert.Equal(RankTestMethod.Exact, t.Method));
            Assert.Equal(expected, tests.Select(t => t.PValue));
            Assert.All(opposite, t => Assert.Equal(observed / 2.0, t.NegativeRankSum));
            Assert.Equal([expected[0], expected[2], expected[1]], opposite.Select(t => t.PValue));
        }
    }

    [Fact]
    public void ChangingEverySign_ExchangesTheOneSidedPValues()
    {
        foreach (var count in new[] { 9, 60, 500, 700 })
        {
            double[] differences = [.. Enumerable.Range(0, count).Select(i => (i * 7 % 23) - 9.0)];
            double[] negated = [.. differences.Select(d => -d)];
            foreach (var method in s_methods.Where(m => count <= 500 || m != RankTestMethod.Exact))
            {
                Assert.Equal(
                    GetPValue(differences, AlternativeHypothesis.Greater), GetPValue(negated, AlternativeHypothesis.Less));
                Assert.Equal(
                    GetPValue(differences, AlternativeHypothesis.Less), GetPValue(negated, AlternativeHypothesis.Greater));
                Assert.Equal(
                    GetPValue(differences, AlternativeHypothesis.TwoSided),
                    GetPValue(negated, AlternativeHypothesis.TwoSided));
                Assert.NotEqual(
                    GetPValue(differences, AlternativeHypothesis.Greater),
                    GetPValue(differences, AlternativeHypothesis.Less));

                double GetPValue(double[] sample, AlternativeHypothesis alternative) =>
                    WilcoxonSignedRankTest.OneSample<double>(sample, alternative, method).PValue;
            }
        }
    }

    [Fact]
    public void AllZeroDifferences_LeaveOnePossibleResult()
    {
        foreach (var method in s_methods)
        {
            foreach (var alternative in s_alternatives)
            {
                foreach (var count in new[] { 1, 4, 1000 })
                {
                    var values = Enumerable.Repeat(2.5, count).ToArray();
                    var test = WilcoxonSignedRankTest.Paired<double>(values, values, alternative, method);
                    Assert.Equal((0.0, 0.0, 1.0), (test.PositiveRankSum, test.NegativeRankSum, test.PValue));
                    Assert.Equal(method == RankTestMethod.Automatic ? RankTestMethod.Exact : method, test.Method);
                    Assert.Equal(
                        test, WilcoxonSignedRankTest.OneSample<double>([0.0, -0.0], alternative, method));
                }
            }
        }
    }

    [Fact]
    public void SamplesThatDifferInLength_AreRefused()
    {
        double[] two = [1, 2];
        double[] three = [1, 2, 3];
        Assert.Throws<NumericsArgumentException>(() => WilcoxonSignedRankTest.Paired<double>(two, three));
        Assert.Throws<NumericsArgumentException>(() => WilcoxonSignedRankTest.Paired<double>(three, two));
        Assert.Throws<NumericsArgumentException>(() => WilcoxonSignedRankTest.Paired<double>([], two));
        Assert.Throws<NumericsArgumentException>(
            () => WilcoxonSignedRankTest.Paired(Series.Create(two), Series.Create(three)));

        // One stored value stands for each of these. Copying the first would need 16 GB.
        Assert.Throws<NumericsArgumentException>(() => WilcoxonSignedRankTest.Paired(
            new ReadOnlyTensorSpan<double>(two, [int.MaxValue], [0]), new ReadOnlyTensorSpan<double>(two)));
    }

    [Fact]
    public void EmptySamples_AreRefused()
    {
        var series = Series.Create(Array.Empty<double>());
        foreach (var method in s_methods)
        {
            Assert.Throws<EmptySequenceException>(
                () => WilcoxonSignedRankTest.Paired<double>([], [], AlternativeHypothesis.Less, method));
            Assert.Throws<EmptySequenceException>(
                () => WilcoxonSignedRankTest.OneSample<double>([], AlternativeHypothesis.Less, method));
            Assert.Throws<EmptySequenceException>(
                () => WilcoxonSignedRankTest.Paired(series, series, AlternativeHypothesis.Less, method));
            Assert.Throws<EmptySequenceException>(
                () => WilcoxonSignedRankTest.OneSample(series, AlternativeHypothesis.Less, method));
            Assert.Throws<EmptySequenceException>(() => WilcoxonSignedRankTest.OneSample(
                new ReadOnlyTensorSpan<double>([1.0]).Slice([0..0]), AlternativeHypothesis.Less, method));
        }
    }

    [Fact]
    public void MissingValues_GiveNoRankSums()
    {
        double[] complete = [1, 2, 3];
        double[] missing = [4, double.NaN, 3];
        foreach (var method in s_methods)
        {
            var used = method == RankTestMethod.Automatic ? RankTestMethod.Exact : method;
            CheckMissing(WilcoxonSignedRankTest.Paired<double>(complete, missing, AlternativeHypothesis.Less, method), used);
            CheckMissing(WilcoxonSignedRankTest.Paired<double>(missing, complete, AlternativeHypothesis.Less, method), used);
            CheckMissing(WilcoxonSignedRankTest.Paired<double>(missing, missing, AlternativeHypothesis.Less, method), used);
            CheckMissing(WilcoxonSignedRankTest.OneSample<double>(missing, AlternativeHypothesis.Less, method), used);
        }

        NaInt<int>[] known = [1, 2];
        NaInt<int>[] unknown = [3, NaInt<int>.Na];
        CheckMissing(
            WilcoxonSignedRankTest.Paired<NaInt<int>>(known, unknown, AlternativeHypothesis.Less), RankTestMethod.Exact);

        static void CheckMissing(WilcoxonSignedRankTestResult test, RankTestMethod used)
        {
            Assert.True(double.IsNaN(test.PositiveRankSum));
            Assert.True(double.IsNaN(test.NegativeRankSum));
            Assert.True(double.IsNaN(test.PValue));
            Assert.Equal((AlternativeHypothesis.Less, used), (test.Alternative, test.Method));
        }
    }

    [Fact]
    public void InfiniteDifferences_CountAsTheLargest()
    {
        const double Infinity = double.PositiveInfinity;
        foreach (var method in s_methods)
        {
            // Both infinite sizes tie.
            var expected = WilcoxonSignedRankTest.OneSample<double>([1, -2, 9, -9, 9], AlternativeHypothesis.Less, method);
            Assert.Equal((9.0, 6.0), (expected.PositiveRankSum, expected.NegativeRankSum));
            Assert.Equal(expected, WilcoxonSignedRankTest.OneSample<double>(
                [1, -2, Infinity, -Infinity, Infinity], AlternativeHypothesis.Less, method));
            Assert.Equal(expected, WilcoxonSignedRankTest.Paired<double>(
                [3, 1, Infinity, 5, 0], [2, 3, 4, Infinity, -Infinity], AlternativeHypothesis.Less, method));

            // One infinity minus the same one is not a number.
            foreach (var infinity in new[] { Infinity, -Infinity })
            {
                var undefined = WilcoxonSignedRankTest.Paired<double>(
                    [1, infinity], [3, infinity], AlternativeHypothesis.Less, method);
                Assert.True(double.IsNaN(undefined.PValue));
                Assert.True(double.IsNaN(undefined.PositiveRankSum));
            }
        }
    }

    [Fact]
    public void TheLimit_SeparatesTheExactCalculationFromTheApproximation()
    {
        // The zeros do not count.
        foreach (var zeros in new[] { 0, 1, 600 })
        {
            Assert.Equal(RankTestMethod.Exact, Run(500, zeros, RankTestMethod.Automatic).Method);
            Assert.Equal(Run(500, zeros, RankTestMethod.Exact), Run(500, zeros, RankTestMethod.Automatic));

            var automatic = Run(501, zeros, RankTestMethod.Automatic);
            Assert.Equal(RankTestMethod.NormalWithContinuityCorrection, automatic.Method);
            Assert.Equal(Run(501, zeros, RankTestMethod.NormalWithContinuityCorrection), automatic);

            // The caller asked for an exact p-value, so an approximation must not take its place.
            var refusal = Assert.Throws<NumericsArgumentException>("method", () => Run(501, zeros, RankTestMethod.Exact));
            Assert.Contains("501", refusal.Message, StringComparison.Ordinal);
        }

        static WilcoxonSignedRankTestResult Run(int count, int zeros, RankTestMethod method)
        {
            int[] differences =
                [.. Enumerable.Range(1, count).Select(i => i % 3 == 0 ? -i : i), .. Enumerable.Repeat(0, zeros)];
            var test = WilcoxonSignedRankTest.OneSample<int>(differences, AlternativeHypothesis.TwoSided, method);
            Assert.Equal(test, WilcoxonSignedRankTest.Paired<int>(
                differences, new int[differences.Length], AlternativeHypothesis.TwoSided, method));
            return test;
        }
    }

    [Fact]
    public void UndefinedDifferences_DoNotCountTowardTheLimit()
    {
        const double Infinity = double.PositiveInfinity;
        (double X, double Y)[] undefined =
            [(Infinity, Infinity), (-Infinity, -Infinity), (double.NaN, 1), (1, double.NaN), (double.NaN, double.NaN)];
        foreach (var (first, second) in undefined)
        {
            foreach (var method in s_methods)
            {
                var used = method == RankTestMethod.Automatic ? RankTestMethod.Exact : method;
                Check(500, first, second, method, used);
            }

            Check(501, first, second, RankTestMethod.Automatic, RankTestMethod.NormalWithContinuityCorrection);
            Assert.Throws<NumericsArgumentException>(
                "method", () => Check(501, first, second, RankTestMethod.Exact, RankTestMethod.Exact));
            Assert.Throws<NumericsArgumentException>("method", () => WilcoxonSignedRankTest.OneSample<double>(
                [.. Enumerable.Repeat(1.0, 501), first - second], method: RankTestMethod.Exact));
        }

        static void Check(int count, double first, double second, RankTestMethod method, RankTestMethod used)
        {
            double[] x = [.. Enumerable.Repeat(1.0, count), first];
            double[] y = [.. Enumerable.Repeat(0.0, count), second];
            var paired = WilcoxonSignedRankTest.Paired<double>(x, y, method: method);
            Assert.True(double.IsNaN(paired.PValue));
            Assert.Equal(used, paired.Method);

            double[] differences = [.. x.Zip(y, (a, b) => a - b)];
            Assert.Equal(paired, WilcoxonSignedRankTest.OneSample<double>(differences, method: method));
        }
    }

    [Fact]
    public void TheApproximation_IsCloseToTheExactPValueAtTheLimit()
    {
        double[] differences = [.. Enumerable.Range(1, 500).Select(i => i % 9 < 4 ? -i : i)];
        foreach (var alternative in s_alternatives)
        {
            var exact = WilcoxonSignedRankTest.OneSample<double>(differences, alternative).PValue;
            var normal = WilcoxonSignedRankTest.OneSample<double>(
                differences, alternative, RankTestMethod.NormalWithContinuityCorrection).PValue;
            Assert.NotEqual(exact, normal);
            Assert.Equal(exact, normal, 5e-4);
        }
    }

    [Fact]
    public void TheContinuityCorrection_StartsTheTailHalfAUnitEarlier()
    {
        // The ranks of the sizes are 1.5, 1.5, 3, 4, 5 and 6. The mean is 10.5, and here the sum is 15.5. One pair of
        // ties takes (8 - 2) / 48 off the variance of 6 x 7 x 13 / 24.
        double[] differences = [1, -1, 3, -4, 5, 6];
        var deviation = Math.Sqrt(22.75 - 0.125);
        var normal = NormalDistribution.Standard;

        CheckTail(AlternativeHypothesis.Greater, normal.UpperProbability(4.5 / deviation), normal.UpperProbability(5 / deviation));
        CheckTail(AlternativeHypothesis.Less, normal.UpperProbability(-5.5 / deviation), normal.UpperProbability(-5 / deviation));
        CheckTail(AlternativeHypothesis.TwoSided, 2 * normal.UpperProbability(4.5 / deviation), 2 * normal.UpperProbability(5 / deviation));

        void CheckTail(AlternativeHypothesis alternative, double with, double without)
        {
            var corrected = WilcoxonSignedRankTest.OneSample<double>(
                differences, alternative, RankTestMethod.NormalWithContinuityCorrection);
            var plain = WilcoxonSignedRankTest.OneSample<double>(
                differences, alternative, RankTestMethod.NormalWithoutContinuityCorrection);
            Assert.Equal((15.5, 5.5), (corrected.PositiveRankSum, corrected.NegativeRankSum));
            Assert.Equal(with, corrected.PValue, 1e-14);
            Assert.Equal(without, plain.PValue, 1e-14);
        }
    }

    [Fact]
    public void TheLongestSpans_StayWithinTheIntegers()
    {
        const long Length = int.MaxValue;
        const long DoubledTotal = Length * (Length + 1);
        var upper = NormalDistribution.Standard.UpperProbability(2);

        // Without ties, put the sum two standard deviations above its mean. The difference between the two sums is then
        // four of them, and the difference between twice the sums is eight.
        var deviation = Math.Sqrt((double)DoubledTotal * ((2.0 * Length) + 1) / 24);
        var gap = (long)(8 * deviation);
        Assert.Equal(1.0, GetPValue(gap, 0, AlternativeHypothesis.Greater) / upper, 1e-8);
        Assert.Equal(1.0, GetPValue(gap, 0, AlternativeHypothesis.TwoSided) / (2 * upper), 1e-8);
        Assert.Equal(0.0, GetPValue(DoubledTotal, 0, AlternativeHypothesis.Greater));
        Assert.Equal(1.0, GetPValue(DoubledTotal, 0, AlternativeHypothesis.Less));

        // If all n sizes are equal, each has rank (n + 1) / 2. The standard deviation of the sum is half of that times
        // √n.
        var n = (UInt128)Length;
        gap = (long)(8 * Math.Sqrt(Length) * (Length + 1) / 4);
        Assert.Equal(1.0, GetPValue(gap, (n * n * n) - n, AlternativeHypothesis.Greater) / upper, 1e-8);

        static double GetPValue(long gap, UInt128 tieCubes, AlternativeHypothesis alternative)
        {
            var positive = (DoubledTotal + gap) / 2;
            return WilcoxonSignedRankTest.GetNormalPValue(
                positive, positive - gap, (int)Length, tieCubes, alternative, continuityCorrection: false);
        }
    }

    [Fact]
    public void IntegerDifferences_AreExact()
    {
        // The differences are -1, 2, -3 and the whole range of the type, which the type itself may not hold.
        Check<byte>();
        Check<sbyte>();
        Check<short>();
        Check<uint>();
        Check<int>();
        Check<long>();
        Check<ulong>();
        Check<nuint>();
        Check<Int128>();
        Check<UInt128>();
        Check<NaInt<int>>();
        Check<NaInt<ulong>>();

        // A double would round all of these differences to the same number.
        var large = BigInteger.One << 1100;
        var test = WilcoxonSignedRankTest.Paired<BigInteger>([large + 1, 0, large + 3], [0, large + 2, 0]);
        Assert.Equal((4.0, 2.0), (test.PositiveRankSum, test.NegativeRankSum));

        static void Check<T>()
            where T : struct, INumber<T>, IMinMaxValue<T>
        {
            var (low, high) = (T.MinValue, T.MaxValue);
            var (one, two, three) = (T.One, T.One + T.One, T.One + T.One + T.One);
            T[] x = [low, low + two, high - three, high];
            T[] y = [low + one, low, high, low];
            var test = WilcoxonSignedRankTest.Paired<T>(x, y);
            Assert.Equal((6.0, 4.0), (test.PositiveRankSum, test.NegativeRankSum));
            Assert.Equal(0.875, test.PValue);
            var swapped = WilcoxonSignedRankTest.Paired<T>(y, x);
            Assert.Equal((4.0, 6.0), (swapped.PositiveRankSum, swapped.NegativeRankSum));
        }
    }

    [Fact]
    public void IntegersOfTheCallersOwnType_SubtractExactly()
    {
        // The type converts to neither of the wide integers, or only to the larger. The differences are -1, 2 and 3.
        Check<uint, double>([0, 2, 3], [1, 0, 0]);
        Check<uint, BigInteger>([0, 2, 3], [1, 0, 0]);
        Check<uint, Int128>([0, 2, 3], [1, 0, 0]);

        // Here the last two differ by one and the larger is the whole range of the type. From 64 bits on, a double would
        // round both to the same number.
        Check<uint, double>([0, uint.MaxValue - 1, uint.MaxValue], [1, 0, 0]);
        Check<int, double>([0, int.MaxValue - 1, int.MaxValue], [1, int.MinValue, int.MinValue]);
        Check<long, double>([0, long.MaxValue - 1, long.MaxValue], [1, long.MinValue, long.MinValue]);
        Check<UInt128, double>([0, UInt128.MaxValue - 1, UInt128.MaxValue], [1, 0, 0]);

        static void Check<T, TOnly>(T[] x, T[] y)
            where T : struct, INumber<T>
        {
            var first = Array.ConvertAll(x, value => new OneWayNumber<T, TOnly>(value));
            var second = Array.ConvertAll(y, value => new OneWayNumber<T, TOnly>(value));
            var test = WilcoxonSignedRankTest.Paired<OneWayNumber<T, TOnly>>(first, second);
            Assert.Equal((5.0, 1.0, 0.5), (test.PositiveRankSum, test.NegativeRankSum, test.PValue));
            var swapped = WilcoxonSignedRankTest.Paired<OneWayNumber<T, TOnly>>(second, first);
            Assert.Equal((1.0, 5.0, 0.5), (swapped.PositiveRankSum, swapped.NegativeRankSum, swapped.PValue));
        }
    }

    [Fact]
    public void DecimalDifferences_AreExactWhateverTheOtherPairs()
    {
        // The differences are 10 and the smallest decimal more, -10 and 20. The decimal type would round the first to
        // 10, which ties with the second.
        const decimal Smallest = 1e-28m;
        decimal[] x = [10, -10, 20];
        decimal[] y = [-Smallest, 0, 0];
        var test = WilcoxonSignedRankTest.Paired<decimal>(x, y);
        Assert.Equal((5.0, 1.0, 0.5), (test.PositiveRankSum, test.NegativeRankSum, test.PValue));

        // A pair with no difference is dropped, so it must not change the others.
        foreach (var equal in new[] { 0, Smallest, 7_000_000_000, 9_000_000_000, 1e20m, decimal.MaxValue, decimal.MinValue })
        {
            Assert.Equal(test, WilcoxonSignedRankTest.Paired<decimal>([.. x, equal], [.. y, equal]));
        }

        // Around eight billion the calculation changes to larger integers. The sizes are twice the value, 1e-18 less
        // and 1.
        foreach (var value in new[] { 1, 7_999_999_999, 8_000_000_000, 8_000_000_001, 1e10m })
        {
            var near = WilcoxonSignedRankTest.Paired<decimal>([value, -value, 0], [-value, value - 1e-18m, 1]);
            Assert.Equal((3.0, 3.0), (near.PositiveRankSum, near.NegativeRankSum));
        }

        // Half the largest decimal rounds up, so this difference is one more than the type can hold.
        const decimal Half = decimal.MaxValue / 2;
        var large = WilcoxonSignedRankTest.Paired<decimal>([Half, 0, 1], [-Half, decimal.MaxValue, 0]);
        Assert.Equal((4.0, 2.0), (large.PositiveRankSum, large.NegativeRankSum));
    }

    [Fact]
    public void TheSmallestInteger_IsLargerInSizeThanTheLargest()
    {
        var test = WilcoxonSignedRankTest.OneSample<int>([int.MinValue, int.MaxValue, -int.MaxValue]);
        Assert.Equal((1.5, 4.5), (test.PositiveRankSum, test.NegativeRankSum));
        var unsigned = WilcoxonSignedRankTest.OneSample<uint>([uint.MaxValue, 0, 1]);
        Assert.Equal((3.0, 0.0), (unsigned.PositiveRankSum, unsigned.NegativeRankSum));
    }

    [Fact]
    public void DifferencesTooLargeForTheirType_KeepTheirOrder()
    {
        // In units of the largest value, the differences are 2, -1.5, 1.75, -1 and 1.5. Then there is a small one, a
        // zero and an infinite one. The sizes that tie are both too large for the type.
        Check<double>(double.MaxValue, double.PositiveInfinity);
        Check<float>(float.MaxValue, float.PositiveInfinity);
        Check<Half>(Half.MaxValue, Half.PositiveInfinity);
        Check<NaFloat<double>>(double.MaxValue, double.PositiveInfinity);
        Check<Decimal32>(Decimal32.MaxValue, Decimal32.PositiveInfinity);
        Check<Decimal64>(Decimal64.MaxValue, Decimal64.PositiveInfinity);
        Check<Decimal128>(Decimal128.MaxValue, Decimal128.PositiveInfinity);

        // A decimal has no infinity, and its subtraction throws.
        const decimal Largest = decimal.MaxValue;
        var test = WilcoxonSignedRankTest.Paired<decimal>(
            [Largest, -Largest, Largest, 0, 2.5m, 7], [-Largest, Largest - 1, 1, Largest, 2.25m, 7]);
        Assert.Equal((5.0 + 2 + 1, 4.0 + 3), (test.PositiveRankSum, test.NegativeRankSum));

        static void Check<T>(T largest, T infinity)
            where T : struct, INumber<T>
        {
            var half = largest / (T.One + T.One);
            var quarter = half / (T.One + T.One);
            T[] x = [largest, -largest, largest, -largest, largest, T.One, T.One, infinity];
            T[] y = [-largest, half, -(half + quarter), T.Zero, -half, T.Zero, T.One, T.Zero];

            // The ranks from the smallest size are 1 for the small one, 2, 3.5 for the two that tie, 5, 6 and 7.
            var test = WilcoxonSignedRankTest.Paired<T>(x, y);
            Assert.Equal((1 + 3.5 + 5 + 6 + 7, 2 + 3.5), (test.PositiveRankSum, test.NegativeRankSum));
        }
    }

    [Fact]
    public void DifferencesTooLargeForTheirType_DoNotRound()
    {
        // The differences are -65536, 65568 and 131008. Half counts in steps of 32 up to its largest value, 65504, so
        // it would need more digits for the second even if it had the range.
        Half[] x = [(Half)(-65504), (Half)65504, (Half)65504];
        Half[] y = [(Half)32, (Half)(-64), (Half)(-65504)];
        var test = WilcoxonSignedRankTest.Paired<Half>(x, y);
        Assert.Equal((5.0, 1.0, 0.5), (test.PositiveRankSum, test.NegativeRankSum, test.PValue));
        Assert.Equal(test, WilcoxonSignedRankTest.Paired<float>(
            Array.ConvertAll(x, value => (float)value), Array.ConvertAll(y, value => (float)value)));

        // The second value of a pair has a fraction here. The differences are -65520.015625, 65520.03125 and 65536.
        test = WilcoxonSignedRankTest.Paired<Half>(
            [(Half)(-65504), (Half)65504, (Half)65504], [(Half)16.015625, (Half)(-16.03125), (Half)(-32)]);
        Assert.Equal((5.0, 1.0), (test.PositiveRankSum, test.NegativeRankSum));

        // In units of the last digit of the largest value, which ends in 9, the second difference is one more in size.
        CheckLastDigit(double.MaxValue, Math.ScaleB(1.0, 971));
        CheckLastDigit(Decimal64.MaxValue, Decimal64.Parse("1e369", CultureInfo.InvariantCulture));
        CheckLastDigit(Decimal128.MaxValue, Decimal128.Parse("1e6111", CultureInfo.InvariantCulture));

        // A floating-point type of the caller's own has no exact conversion, so 2 and -1.5 times its largest value tie.
        var own = WilcoxonSignedRankTest.Paired<OneWayNumber<double, double>>(
            [new(double.MaxValue), new(-double.MaxValue), new(1)], [new(-double.MaxValue), new(double.MaxValue / 2), new(0)]);
        Assert.Equal((3.5, 2.5), (own.PositiveRankSum, own.NegativeRankSum));

        static void CheckLastDigit<T>(T largest, T unit)
            where T : struct, INumber<T>
        {
            var test = WilcoxonSignedRankTest.Paired<T>([-largest, largest, largest], [unit, -(unit + unit), -largest]);
            Assert.Equal((5.0, 1.0), (test.PositiveRankSum, test.NegativeRankSum));
        }
    }

    [Fact]
    public void Rounding_CanSeparateDifferencesThatShouldTie()
    {
        // The README gives this example. The differences are 0.1, 0.2, -0.1, 0.4 and -0.1.
        double[] x = [0.3, 0.3, 0.1, 0.7, 0.7];
        double[] y = [0.2, 0.1, 0.2, 0.3, 0.8];
        var rounded = WilcoxonSignedRankTest.Paired<double>(x, y);
        Assert.Equal((10.0, 5.0, 0.625), (rounded.PositiveRankSum, rounded.NegativeRankSum, rounded.PValue));

        var exact = WilcoxonSignedRankTest.Paired<decimal>([0.3m, 0.3m, 0.1m, 0.7m, 0.7m], [0.2m, 0.1m, 0.2m, 0.3m, 0.8m]);
        Assert.Equal((11.0, 4.0, 0.5), (exact.PositiveRankSum, exact.NegativeRankSum, exact.PValue));

        double[] differences = [.. x.Zip(y, (first, second) => Math.Round(first - second, 1))];
        Assert.Equal(exact, WilcoxonSignedRankTest.OneSample<double>(differences));
    }

    [Fact]
    public void SpansTensorsAndSeries_AgreeAndKeepTheirOrder()
    {
        double[] x = [4, 1, 3, 3, 7, 5];
        double[] y = [2, 3, 0, 3, 8, 1];
        double[] differences = [2, -2, 3, 0, -1, 4];
        double[] spacedX = [4, -1, 1, -1, 3, -1, 3, -1, 7, -1, 5];
        double[] spacedDifferences = [2, 9, -2, 9, 3, 9, 0, 9, -1, 9, 4];
        const AlternativeHypothesis Greater = AlternativeHypothesis.Greater;
        var expected = WilcoxonSignedRankTest.Paired<double>(x, y, Greater);
        Assert.Equal((11.5, 3.5), (expected.PositiveRankSum, expected.NegativeRankSum));

        Assert.Equal(expected, WilcoxonSignedRankTest.Paired(
            new ReadOnlyTensorSpan<double>(spacedX, [6], [2]), new ReadOnlyTensorSpan<double>(y), Greater));
        Assert.Equal(expected, WilcoxonSignedRankTest.OneSample(
            new ReadOnlyTensorSpan<double>(spacedDifferences, [6], [2]), Greater));
        Assert.Equal(expected, WilcoxonSignedRankTest.OneSample<double>(differences, Greater));
        Assert.Equal(expected, WilcoxonSignedRankTest.Paired(Series.Create(x), Series.Create(y), Greater));
        Assert.Equal(expected, WilcoxonSignedRankTest.OneSample(Series.Create(differences), Greater));
        Assert.Equal([4, 1, 3, 3, 7, 5], x);
        Assert.Equal([2, 3, 0, 3, 8, 1], y);
        Assert.Equal([2, -2, 3, 0, -1, 4], differences);
    }

    [Fact]
    public void ArgumentsThatTheTestCannotTake_AreRefused()
    {
        double[] sample = [1, 2];
        var series = Series.Create(sample);
        Assert.Throws<ArgumentOutOfRangeException>(
            "alternative", () => WilcoxonSignedRankTest.Paired<double>(sample, sample, (AlternativeHypothesis)3));
        Assert.Throws<ArgumentOutOfRangeException>(
            "alternative", () => WilcoxonSignedRankTest.OneSample<double>(sample, (AlternativeHypothesis)3));
        foreach (var method in new[] { (RankTestMethod)(-1), (RankTestMethod)4 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("method", () => WilcoxonSignedRankTest.Paired<double>(
                sample, sample, AlternativeHypothesis.Less, method));
            Assert.Throws<ArgumentOutOfRangeException>("method", () => WilcoxonSignedRankTest.OneSample<double>(
                sample, AlternativeHypothesis.Less, method));
        }

        Assert.Throws<ArgumentNullException>("x", () => WilcoxonSignedRankTest.Paired(null!, series));
        Assert.Throws<ArgumentNullException>("y", () => WilcoxonSignedRankTest.Paired(series, null!));
        Assert.Throws<ArgumentNullException>(
            "differences", () => WilcoxonSignedRankTest.OneSample((IReadOnlySeries<double>)null!));
        Assert.Throws<NumericsArgumentException>("x", () => WilcoxonSignedRankTest.Paired(
            new ReadOnlyTensorSpan<double>(sample, [1, 2]), new ReadOnlyTensorSpan<double>(sample)));
        Assert.Throws<NumericsArgumentException>("differences", () => WilcoxonSignedRankTest.OneSample(
            new ReadOnlyTensorSpan<double>(sample, [1, 2])));
    }

    [Fact]
    public void ATensorLongerThanASpan_Overflows()
    {
        double[] sample = [1, 2];
        var length = nint.CreateChecked(int.MaxValue + 1L);

        // One stored value stands for all of them.
        Assert.Throws<OverflowException>(() => WilcoxonSignedRankTest.Paired(
            new ReadOnlyTensorSpan<double>(sample, [length], [0]), new ReadOnlyTensorSpan<double>(sample)));
        Assert.Throws<OverflowException>(() => WilcoxonSignedRankTest.Paired(
            new ReadOnlyTensorSpan<double>(sample), new ReadOnlyTensorSpan<double>(sample, [length], [0])));
        Assert.Throws<OverflowException>(() => WilcoxonSignedRankTest.OneSample(
            new ReadOnlyTensorSpan<double>(sample, [length], [0])));
    }

    [Fact]
    public void AMedianOfZero_CanGiveASmallPValue()
    {
        // The README gives this example.
        double[] changes = [.. Enumerable.Repeat(-1.0, 12), 0, .. Enumerable.Repeat(5.0, 12)];
        Assert.Equal(0.0, Stats.Median<double>(changes));
        var test = WilcoxonSignedRankTest.OneSample<double>(changes);
        Assert.Equal((222.0, 78.0), (test.PositiveRankSum, test.NegativeRankSum));
        Assert.Equal(0.0339, test.PValue, 5e-5);
    }

    [Fact]
    public void EqualSizes_MakeTheApproximationPoor()
    {
        // The README warns about this example. With one size, only the number of positive differences counts.
        int[] differences = [.. Enumerable.Repeat(1, 531), .. Enumerable.Repeat(-1, 469)];
        Assert.Equal(0.0499, WilcoxonSignedRankTest.OneSample<int>(differences).PValue, 5e-5);
        Assert.Equal(0.0537, BinomialTest.Exact(531, 1000, 0.5, ExactTail.Doubled).PValue, 5e-5);
    }
}
