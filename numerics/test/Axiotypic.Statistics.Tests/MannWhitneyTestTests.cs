// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class MannWhitneyTestTests
{
    private static readonly AlternativeHypothesis[] s_alternatives =
        [AlternativeHypothesis.TwoSided, AlternativeHypothesis.Greater, AlternativeHypothesis.Less];

    private static readonly RankTestMethod[] s_methods =
    [
        RankTestMethod.Automatic, RankTestMethod.Exact, RankTestMethod.NormalWithContinuityCorrection,
        RankTestMethod.NormalWithoutContinuityCorrection,
    ];

    [Fact]
    public void SeparatedPairs_CountOneOfSixAssignments()
    {
        double[] low = [1, 2];
        double[] high = [3, 4];
        var test = MannWhitneyTest.TwoSample(low, high);

        Assert.Equal(0.0, test.Statistic);
        Assert.Equal(1.0 / 3, test.PValue);
        Assert.Equal(AlternativeHypothesis.TwoSided, test.Alternative);
        Assert.Equal(RankTestMethod.Exact, test.Method);
        Assert.Equal(1.0 / 6, MannWhitneyTest.TwoSample(low, high, AlternativeHypothesis.Less).PValue);
        Assert.Equal(1.0, MannWhitneyTest.TwoSample(low, high, AlternativeHypothesis.Greater).PValue);
    }

    [Fact]
    public void Greater_FavorsLargerValuesInTheFirstSample()
    {
        int[] high = [6, 5, 7];
        int[] low = [1, 3, 2];

        // Only one of the 20 assignments puts the three largest values in the first sample.
        var greater = MannWhitneyTest.TwoSample(high, low, AlternativeHypothesis.Greater);
        Assert.Equal(9.0, greater.Statistic);
        Assert.Equal(0.05, greater.PValue);
        Assert.Equal(AlternativeHypothesis.Greater, greater.Alternative);
        Assert.Equal(1.0, MannWhitneyTest.TwoSample(high, low, AlternativeHypothesis.Less).PValue);
        Assert.InRange(
            MannWhitneyTest.TwoSample(
                high, low, AlternativeHypothesis.Greater, RankTestMethod.NormalWithContinuityCorrection).PValue,
            0.03, 0.05);
    }

    [Fact]
    public void EverySmallPatternOfTies_MatchesAListOfAllAssignments()
    {
        var checkedPatterns = 0;
        for (var n = 2; n <= 8; n++)
        {
            // A set bit says that an observation is larger than the one before it. Otherwise the two are equal.
            for (var steps = 0; steps < 1 << (n - 1); steps++)
            {
                var values = new int[n];
                for (var i = 1; i < n; i++)
                {
                    values[i] = values[i - 1] + ((steps >> (i - 1)) & 1);
                }

                // Each set of positions can be the first sample. Compare every pair to find twice U.
                var assignments = Enumerable.Range(1, (1 << n) - 2)
                    .Select(set => (
                        First: values.Where((_, i) => (set >> i & 1) == 1).ToArray(),
                        Second: values.Where((_, i) => (set >> i & 1) == 0).ToArray()))
                    .GroupBy(a => a.First.Length);

                foreach (var sizes in assignments)
                {
                    var doubled = sizes.Select(a => a.First.Sum(f => a.Second.Sum(s => 1 + Math.Sign(f - s)))).ToArray();
                    foreach (var ((first, second), observed) in sizes.Zip(doubled).DistinctBy(a => a.Second))
                    {
                        Check(first, second, observed, doubled);
                    }

                    checkedPatterns++;
                }
            }
        }

        // There are 2^(n - 1) patterns of ties and n - 1 sizes of the first sample.
        Assert.Equal(Enumerable.Range(2, 7).Sum(n => (n - 1) << (n - 1)), checkedPatterns);

        static void Check(int[] first, int[] second, int observed, int[] doubled)
        {
            var all = (double)doubled.Length;
            var less = doubled.Count(u => u <= observed) / all;
            var greater = doubled.Count(u => u >= observed) / all;
            double[] expected = [Math.Min(1.0, 2.0 * Math.Min(less, greater)), greater, less];
            var tests = s_alternatives.Select(a => MannWhitneyTest.TwoSample(first, second, a)).ToArray();
            var swapped = s_alternatives.Select(a => MannWhitneyTest.TwoSample(second, first, a)).ToArray();

            Assert.All(tests, t => Assert.Equal(observed / 2.0, t.Statistic));
            Assert.All(tests, t => Assert.Equal(RankTestMethod.Exact, t.Method));
            Assert.Equal(expected, tests.Select(t => t.PValue));
            Assert.All(swapped, t => Assert.Equal((first.Length * second.Length) - (observed / 2.0), t.Statistic));
            Assert.Equal([expected[0], expected[2], expected[1]], swapped.Select(t => t.PValue));
        }
    }

    [Fact]
    public void EqualValues_LeaveOnePossibleStatistic()
    {
        foreach (var (first, second) in new[] { (1, 1), (3, 2), (2, 5), (100, 100) })
        {
            foreach (var method in s_methods)
            {
                Check(first, second, method, method == RankTestMethod.Automatic ? RankTestMethod.Exact : method);
            }
        }

        // These have too many pairs for the exact calculation.
        Check(20_000, 30_000, RankTestMethod.Automatic, RankTestMethod.NormalWithContinuityCorrection);
        Check(20_000, 30_000, RankTestMethod.NormalWithoutContinuityCorrection,
            RankTestMethod.NormalWithoutContinuityCorrection);

        static void Check(int first, int second, RankTestMethod method, RankTestMethod used)
        {
            var x = Enumerable.Repeat(2.5, first).ToArray();
            var y = Enumerable.Repeat(2.5, second).ToArray();
            foreach (var alternative in s_alternatives)
            {
                var test = MannWhitneyTest.TwoSample(x, y, alternative, method);
                Assert.Equal(0.5 * first * second, test.Statistic);
                Assert.Equal(1.0, test.PValue);
                Assert.Equal(used, test.Method);
            }
        }
    }

    [Fact]
    public void EmptySamples_AreRefused()
    {
        double[] sample = [1, 2];
        foreach (var method in s_methods)
        {
            Assert.Throws<EmptySequenceException>(
                () => MannWhitneyTest.TwoSample<double>([], sample, AlternativeHypothesis.Less, method));
            Assert.Throws<EmptySequenceException>(
                () => MannWhitneyTest.TwoSample<double>(sample, [], AlternativeHypothesis.Less, method));
            Assert.Throws<EmptySequenceException>(
                () => MannWhitneyTest.TwoSample<double>([], [], AlternativeHypothesis.Less, method));
        }

        Assert.Throws<EmptySequenceException>(
            () => MannWhitneyTest.TwoSample(Series.Create(sample), Series.Create(Array.Empty<double>())));
        Assert.Throws<EmptySequenceException>(
            () => MannWhitneyTest.TwoSample(
                new ReadOnlyTensorSpan<double>(sample).Slice([0..0]), new ReadOnlyTensorSpan<double>(sample)));
    }

    [Fact]
    public void MissingValues_GiveNoStatistic()
    {
        double[] complete = [1, 2, 3];
        double[] missing = [1, double.NaN, 3];
        foreach (var (x, y) in new[] { (complete, missing), (missing, complete), (missing, missing) })
        {
            foreach (var method in s_methods)
            {
                var test = MannWhitneyTest.TwoSample(x, y, AlternativeHypothesis.Greater, method);
                Assert.True(double.IsNaN(test.Statistic));
                Assert.True(double.IsNaN(test.PValue));
                Assert.Equal(AlternativeHypothesis.Greater, test.Alternative);
                Assert.Equal(method == RankTestMethod.Automatic ? RankTestMethod.Exact : method, test.Method);
            }
        }

        NaInt<int>[] known = [1, 2];
        NaInt<int>[] unknown = [3, NaInt<int>.Na];
        Assert.True(double.IsNaN(MannWhitneyTest.TwoSample(known, unknown).PValue));
    }

    [Fact]
    public void InfiniteValues_CountAsTheLargestAndTheSmallest()
    {
        double[] x = [double.NegativeInfinity, 2, 5, double.PositiveInfinity];
        double[] y = [1, 3, double.PositiveInfinity];
        double[] finiteX = [-10, 2, 5, 10];
        double[] finiteY = [1, 3, 10];
        foreach (var method in s_methods)
        {
            Assert.Equal(
                MannWhitneyTest.TwoSample(finiteX, finiteY, AlternativeHypothesis.Less, method),
                MannWhitneyTest.TwoSample(x, y, AlternativeHypothesis.Less, method));
        }

        // The first sample has the larger value in 0, 1, 2 and 2 pairs, and one pair ties.
        Assert.Equal(5.5, MannWhitneyTest.TwoSample(x, y).Statistic);
    }

    [Fact]
    public void BothZeros_AreEqual()
    {
        double[] zeros = [-0.0, 0.0, 1.0];
        double[] others = [0.0, -0.0, -1.0];
        int[] wholeZeros = [0, 0, 1];
        int[] wholeOthers = [0, 0, -1];
        Assert.Equal(
            MannWhitneyTest.TwoSample(wholeZeros, wholeOthers), MannWhitneyTest.TwoSample(zeros, others));
    }

    [Fact]
    public void TheLimit_SeparatesTheExactCalculationFromTheApproximation()
    {
        foreach (var (first, second) in new[] { (100, 100), (50, 200), (1, 10_000), (10_000, 1) })
        {
            Assert.Equal(RankTestMethod.Exact, Run(first, second, RankTestMethod.Automatic).Method);
            Assert.Equal(
                Run(first, second, RankTestMethod.Exact), Run(first, second, RankTestMethod.Automatic));
        }

        foreach (var (first, second) in new[] { (101, 100), (73, 137), (1, 10_001), (10_001, 1), (70_000, 70_000) })
        {
            var automatic = Run(first, second, RankTestMethod.Automatic);
            Assert.Equal(RankTestMethod.NormalWithContinuityCorrection, automatic.Method);
            Assert.Equal(Run(first, second, RankTestMethod.NormalWithContinuityCorrection), automatic);

            // The caller asked for an exact p-value, so an approximation must not take its place.
            var refusal = Assert.Throws<NumericsArgumentException>(
                "method", () => Run(first, second, RankTestMethod.Exact));
            Assert.Contains(
                ((long)first * second).ToString(CultureInfo.InvariantCulture), refusal.Message, StringComparison.Ordinal);
        }

        static MannWhitneyTestResult Run(int first, int second, RankTestMethod method) =>
            MannWhitneyTest.TwoSample(
                Enumerable.Range(0, first).ToArray(), Enumerable.Range(1, second).ToArray(),
                AlternativeHypothesis.TwoSided, method);
    }

    [Fact]
    public void TheContinuityCorrection_StartsTheTailHalfAUnitEarlier()
    {
        // Without ties the variance of U is 5 x 4 x 10 / 12. Its mean is 10, and here it is 19.
        double[] x = [10.2, 11.5, 9.8, 12.1, 10.9];
        double[] y = [8.9, 9.4, 10.1, 9.0];
        var deviation = Math.Sqrt(200.0 / 12);
        var normal = NormalDistribution.Standard;

        CheckTail(AlternativeHypothesis.Greater, normal.UpperProbability(8.5 / deviation), normal.UpperProbability(9 / deviation));
        CheckTail(AlternativeHypothesis.Less, normal.UpperProbability(-9.5 / deviation), normal.UpperProbability(-9 / deviation));
        CheckTail(AlternativeHypothesis.TwoSided, 2 * normal.UpperProbability(8.5 / deviation), 2 * normal.UpperProbability(9 / deviation));

        void CheckTail(AlternativeHypothesis alternative, double with, double without)
        {
            var corrected = MannWhitneyTest.TwoSample(x, y, alternative, RankTestMethod.NormalWithContinuityCorrection);
            var plain = MannWhitneyTest.TwoSample(x, y, alternative, RankTestMethod.NormalWithoutContinuityCorrection);
            Assert.Equal(19.0, corrected.Statistic);
            Assert.Equal(with, corrected.PValue, 1e-14);
            Assert.Equal(without, plain.PValue, 1e-14);
            Assert.True(corrected.PValue > plain.PValue);
        }
    }

    [Fact]
    public void TheLongestSpans_StayWithinTheIntegers()
    {
        const long Length = int.MaxValue;
        const long Pairs = Length * Length;
        var deviation = Math.Sqrt((double)Pairs * ((2.0 * Length) + 1) / 12);

        // Without ties, put U two standard deviations above its mean.
        var doubledU = Pairs + (long)(4 * deviation);
        var upper = NormalDistribution.Standard.UpperProbability(2);
        Assert.Equal(1.0, GetPValue(doubledU, 0, AlternativeHypothesis.Greater) / upper, 1e-8);
        Assert.Equal(1.0, GetPValue(doubledU, 0, AlternativeHypothesis.TwoSided) / (2 * upper), 1e-8);
        Assert.Equal(1.0, GetPValue(Pairs, 0, AlternativeHypothesis.TwoSided));
        Assert.Equal(0.0, GetPValue(2 * Pairs, 0, AlternativeHypothesis.Greater));
        Assert.Equal(0.0, GetPValue(0, 0, AlternativeHypothesis.TwoSided));

        // If all but one of n values are equal, t³ - t for the others leaves 3n(n - 1) of n³ - n. Twice the standard
        // deviation is then the square root of the number of pairs. Subtracting in doubles would lose half the digits.
        UInt128 others = (2 * (UInt128)Length) - 1;
        var tieCubes = (others * others * others) - others;
        Assert.Equal(
            NormalDistribution.Standard.UpperProbability(1),
            GetPValue(Pairs + Length, tieCubes, AlternativeHypothesis.Greater), 1e-14);

        static double GetPValue(long doubledU, UInt128 tieCubes, AlternativeHypothesis alternative) =>
            MannWhitneyTest.GetNormalPValue(doubledU, Length, Length, tieCubes, alternative, continuityCorrection: false);
    }

    [Fact]
    public void ATwoSidedPValue_IsNotLostWhenOneTailRoundsToZero()
    {
        // Three of four equal values give a standard deviation of 1, so this distance is 38.5 of them. By mpmath, the tail
        // beyond it is 0.285 of the smallest double, which rounds to zero. Two tails are 0.570 of it, which does not.
        const long DoubledU = 4 + 77;
        Assert.Equal(0.0, GetPValue(AlternativeHypothesis.Greater));
        Assert.Equal(double.Epsilon, GetPValue(AlternativeHypothesis.TwoSided));

        static double GetPValue(AlternativeHypothesis alternative) =>
            MannWhitneyTest.GetNormalPValue(DoubledU, 2, 2, (3 * 3 * 3) - 3, alternative, continuityCorrection: false);
    }

    [Fact]
    public void TheResult_DependsOnlyOnTheOrderOfTheValues()
    {
        int[] x = [4, 1, 3, 3, 7];
        int[] y = [2, 3, 0, 1];
        var expected = MannWhitneyTest.TwoSample(x, y, AlternativeHypothesis.Greater);

        // In order, the values of the first sample are above 4, 1, 3, 3 and 4 of the second, and three of them tie.
        Assert.Equal(16.5, expected.Statistic);

        Check(i => (double)(i * i * i));
        Check(i => (Half)i);
        Check(i => decimal.MaxValue - 10 + i);
        Check(i => (sbyte)(i - 128));

        // A double cannot hold these, and rounding would make them all equal.
        Check(i => (BigInteger.One << 1100) + i);
        Check(i => long.MaxValue - 10 + i);

        void Check<T>(Func<int, T> convert)
            where T : struct, INumber<T>
        {
            var first = x.Select(convert).ToArray();
            var second = y.Select(convert).ToArray();
            Assert.Equal(expected, MannWhitneyTest.TwoSample(first, second, AlternativeHypothesis.Greater));
        }
    }

    [Fact]
    public void SpansTensorsAndSeries_AgreeAndKeepTheirOrder()
    {
        double[] x = [4, 1, 3, 3, 7, 5];
        double[] y = [2, 3, 0, 1];
        double[] spacedX = [4, -1, 1, -1, 3, -1, 3, -1, 7, -1, 5];
        var expected = MannWhitneyTest.TwoSample(x, y, AlternativeHypothesis.Greater);

        Assert.Equal(expected, MannWhitneyTest.TwoSample(
            new ReadOnlyTensorSpan<double>(spacedX, [6], [2]), new ReadOnlyTensorSpan<double>(y),
            AlternativeHypothesis.Greater));
        var series = Series.Create(x);
        Assert.Equal(expected, MannWhitneyTest.TwoSample(series, Series.Create(y), AlternativeHypothesis.Greater));
        Assert.Equal([4, 1, 3, 3, 7, 5], x);
        Assert.Equal([2, 3, 0, 1], y);
        Assert.Equal([4, 1, 3, 3, 7, 5], series.ToArray());
    }

    [Fact]
    public void ArgumentsThatTheTestCannotTake_AreRefused()
    {
        double[] sample = [1, 2];
        var series = Series.Create(sample);
        Assert.Throws<ArgumentOutOfRangeException>(
            "alternative", () => MannWhitneyTest.TwoSample(sample, sample, (AlternativeHypothesis)3));
        foreach (var method in new[] { (RankTestMethod)(-1), (RankTestMethod)4 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                "method", () => MannWhitneyTest.TwoSample(sample, sample, AlternativeHypothesis.Less, method));
        }

        Assert.Throws<ArgumentNullException>("x", () => MannWhitneyTest.TwoSample(null!, series));
        Assert.Throws<ArgumentNullException>("y", () => MannWhitneyTest.TwoSample(series, null!));
        Assert.Throws<NumericsArgumentException>("x", () => MannWhitneyTest.TwoSample(
            new ReadOnlyTensorSpan<double>(sample, [1, 2]), new ReadOnlyTensorSpan<double>(sample)));

        // One stored value stands for each of these. Copying them first would need 32 GB.
        Assert.Throws<NumericsArgumentException>("method", () =>
        {
            var repeated = new ReadOnlyTensorSpan<double>(sample, [int.MaxValue], [0]);
            MannWhitneyTest.TwoSample(repeated, repeated, AlternativeHypothesis.TwoSided, RankTestMethod.Exact);
        });
    }

    [Fact]
    public void ATensorLongerThanASpan_Overflows()
    {
        double[] sample = [1, 2];
        var length = nint.CreateChecked(int.MaxValue + 1L);
        foreach (var method in s_methods)
        {
            // One stored value stands for all of them.
            Assert.Throws<OverflowException>(() => MannWhitneyTest.TwoSample(
                new ReadOnlyTensorSpan<double>(sample, [length], [0]),
                new ReadOnlyTensorSpan<double>(sample), AlternativeHypothesis.TwoSided, method));
            Assert.Throws<OverflowException>(() => MannWhitneyTest.TwoSample(
                new ReadOnlyTensorSpan<double>(sample),
                new ReadOnlyTensorSpan<double>(sample, [length], [0]),
                AlternativeHypothesis.TwoSided, method));
        }
    }

    [Fact]
    public void ATwoSidedPValue_DoublesTheSmallerTailOfAnAsymmetricDistribution()
    {
        // One assignment gives a U of 3 and three give 1. The mean is 1.5, so only one of the four is as far from it as 3.
        int[] x = [1];
        int[] y = [0, 0, 0];
        var test = MannWhitneyTest.TwoSample(x, y);
        Assert.Equal((3.0, 0.5), (test.Statistic, test.PValue));
        Assert.Equal(0.25, MannWhitneyTest.TwoSample(x, y, AlternativeHypothesis.Greater).PValue);
    }

    [Fact]
    public void NearlyAllEqualValues_MakeTheApproximationPoor()
    {
        // The README warns about this example. U is this far from its mean only if all four ones are in the same sample.
        int[] x = [.. Enumerable.Repeat(1, 4), .. Enumerable.Repeat(0, 996)];
        var y = new int[1000];
        Assert.Equal(0.0454, MannWhitneyTest.TwoSample(x, y).PValue, 5e-5);

        // With two different values, a table of the counts gives the exact p-value.
        var exact = FisherExact.Test(TwoWayTable.Analyze([4, 996, 0, 1000], 2, 2), ExactTail.Doubled).PValue;
        Assert.Equal(0.1246, exact, 5e-5);
    }

    [Fact]
    public void EqualMedians_CanGiveASmallPValue()
    {
        // Both medians are 20, but the first sample has the larger value in 161 pairs and one pair ties. The README gives
        // this example. The reference file has the p-value with all its digits.
        double[] x = [19, 19, 19, 19, 19, 19, 19, 20, 60, 60, 60, 60, 60, 60, 60];
        double[] y = [5, 5, 5, 5, 5, 5, 5, 20, 21, 21, 21, 21, 21, 21, 21];
        Assert.Equal(Stats.Median<double>(x), Stats.Median<double>(y));
        var test = MannWhitneyTest.TwoSample(x, y);
        Assert.Equal(161.5, test.Statistic);
        Assert.Equal(0.0347, test.PValue, 5e-5);
    }
}
