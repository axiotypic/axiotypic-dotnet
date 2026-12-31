// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class KruskalWallisTestTests
{
    private const double Tolerance = 1e-12;

    // A rounding error in the statistic changes a small probability by several times as much.
    private const double ProbabilityTolerance = 1e-11;

    private static readonly JsonElement s_reference = ReferenceFile.Load("kruskal_wallis.json").GetProperty("cases");

    public static TheoryData<string> References => ReferenceFile.Names(s_reference);

    [Fact]
    public void SeparatedSamplesMatchTheHandCalculation()
    {
        // The rank sums are 3, 7 and 11, so H = 12 / 42 × (9 + 49 + 121) / 2 − 21. These samples are too small for the
        // p-value to be useful.
        var test = KruskalWallisTest.IndependentSamples<double>([[1, 2], [3, 4], [5, 6]]);
        AssertClose(32.0 / 7, test.Statistic, Tolerance);
        Assert.Equal(2, test.DegreesOfFreedom);
        Assert.Equal(2, test.SmallestSampleSize);
    }

    [Fact]
    public void TiesMatchTheHandCalculation()
    {
        // The ranks are 1 and 2.5, 2.5 and 4.5, and 4.5 and 6. Without a correction, H = 3.5. The two pairs of equal
        // values divide it by 1 − 12 / 210.
        var test = KruskalWallisTest.IndependentSamples<double>([[1, 2], [2, 3], [3, 4]]);
        AssertClose(245.0 / 66, test.Statistic, Tolerance);
    }

    [Theory]
    [MemberData(nameof(References))]
    public void EveryReferenceMatches(string name)
    {
        var entry = s_reference.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        var samples = entry.GetProperty("samples").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        var test = KruskalWallisTest.IndependentSamples(samples);
        AssertClose(entry.GetProperty("statistic").GetDouble(), test.Statistic, Tolerance);
        AssertClose(entry.GetProperty("pValue").GetDouble(), test.PValue, ProbabilityTolerance);
        Assert.Equal(entry.GetProperty("degreesOfFreedom").GetInt32(), test.DegreesOfFreedom);
        Assert.Equal(entry.GetProperty("smallestSampleSize").GetInt32(), test.SmallestSampleSize);
    }

    [Fact]
    public void ReorderingSamplesOrValuesChangesNothing()
    {
        double[][] samples = [[4, 9, 1, 4], [7, 2, 8, 9, 9, 3, 5], [6, 4, 10, 12, 0]];
        var expected = KruskalWallisTest.IndependentSamples(samples).Statistic;

        foreach (var order in new int[][] { [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0] })
        {
            var test = KruskalWallisTest.IndependentSamples(Array.ConvertAll(order, i => samples[i]));
            AssertClose(expected, test.Statistic, Tolerance);
        }

        var reversed = Array.ConvertAll(samples, sample => sample.Reverse().ToArray());
        AssertClose(expected, KruskalWallisTest.IndependentSamples(reversed).Statistic, Tolerance);
        Assert.Equal([4, 9, 1, 4], samples[0]);
    }

    [Fact]
    public void ReversingManySamplesChangesNothing()
    {
        // Two large sums come first, and each of the 20,000 that follow then loses digits if it is added on its own.
        double[] more = [0, 0, 0, 0, 1, 1, 1, 1, 1];
        double[] fewer = [0, 0, 0, 0, 0, 1, 1, 1, 1];
        double[][] samples =
        [
            new double[8900], [.. Enumerable.Repeat(1.0, 8900)],
            .. Enumerable.Range(0, 20_000).Select(i => i % 2 == 0 ? more : fewer),
        ];

        // For two different values, H is a sum of whole-number fractions. Python's fractions give this value.
        const double Expected = 20022.120997640715;
        var forward = KruskalWallisTest.IndependentSamples(samples);
        AssertClose(Expected, forward.Statistic, Tolerance);
        Array.Reverse(samples);
        var backward = KruskalWallisTest.IndependentSamples(samples);
        AssertClose(Expected, backward.Statistic, Tolerance);
        AssertClose(forward.PValue, backward.PValue, ProbabilityTolerance);
    }

    [Fact]
    public void ManyTiesGiveTheApproximationThatTheGuideWarnsAbout()
    {
        // The exact p-value is 0.1, because the one is in the first sample in 10 of its 100 possible places.
        var test = KruskalWallisTest.IndependentSamples<double>([[0, 0, 0, 0, 0, 0, 0, 0, 0, 1], new double[90]]);
        AssertClose(9.0, test.Statistic, Tolerance);
        Assert.Equal(0.0027, test.PValue, 0.00005);
        Assert.Equal(10, test.SmallestSampleSize);
    }

    [Fact]
    public void OnlyTheOrderOfTheValuesMatters()
    {
        double[][] samples = [[4, 9, 1, 4], [7, 2, 8, 9, 9, 3, 5], [6, 4, 10, 12, 1]];
        var expected = KruskalWallisTest.IndependentSamples(samples);
        var stretched = Array.ConvertAll(samples, sample => Array.ConvertAll(sample, v => Math.ScaleB(1.0, (int)(80 * v))));
        Assert.Equal(expected, KruskalWallisTest.IndependentSamples(stretched));
    }

    [Fact]
    public void EveryInputTypeGivesTheSameResult()
    {
        int[][] samples = [[4, 9, 1], [7, 2, 8, 9], [6, 4]];
        var expected = KruskalWallisTest.IndependentSamples(samples);
        IReadOnlyList<IReadOnlySeries<int>> series = [.. samples.Select(s => Series.Create(s))];
        Assert.Equal(expected, KruskalWallisTest.IndependentSamples(series));
        Assert.Equal(
            expected, KruskalWallisTest.IndependentSamples(Array.ConvertAll(samples, s => Array.ConvertAll(s, v => (decimal)v))));

        // As doubles, these three neighbors would be equal.
        var large = 1L << 60;
        Assert.Equal(
            KruskalWallisTest.IndependentSamples<long>([[1, 2], [3, 4]]),
            KruskalWallisTest.IndependentSamples<long>([[large, large + 1], [large + 2, large + 3]]));
    }

    [Fact]
    public void EqualMeanRanksGiveAStatisticOfZero()
    {
        var test = KruskalWallisTest.IndependentSamples<double>([[1, 4], [2, 3]]);
        Assert.Equal(0.0, test.Statistic);
        Assert.Equal(1.0, test.PValue);
    }

    [Fact]
    public void EqualValuesLeaveNothingToTest()
    {
        var test = KruskalWallisTest.IndependentSamples<double>([[5, 5, 5], [5, 5], [5]]);
        Assert.True(double.IsNaN(test.Statistic));
        Assert.True(double.IsNaN(test.PValue));
        Assert.Equal(2, test.DegreesOfFreedom);
        Assert.Equal(1, test.SmallestSampleSize);

        // Both zeros have the same rank.
        Assert.True(double.IsNaN(KruskalWallisTest.IndependentSamples<double>([[0.0], [-0.0]]).Statistic));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AValueThatIsNotFiniteIsRefused(double value)
    {
        Assert.Throws<NumericsArgumentException>(
            "samples", () => KruskalWallisTest.IndependentSamples<double>([[1, 2], [3, value], [4, 5]]));
        Assert.Throws<NumericsArgumentException>(
            "samples", () => KruskalWallisTest.IndependentSamples([Series.Create([1.0, value]), Series.Create([2.0])]));
    }

    [Fact]
    public void MoreValuesThanAnInt32CanCountAreRefused()
    {
        // One array in every place gives 2¹⁶ × 2¹⁵ = 2³¹ values, one more than the limit, in little memory.
        var sample = new byte[1 << 16];
        var samples = Enumerable.Repeat(sample, 1 << 15).ToArray();
        Assert.Throws<OverflowException>(() => KruskalWallisTest.IndependentSamples(samples));
    }

    [Fact]
    public void SamplesThatTheTestCannotTakeAreRefused()
    {
        Assert.Throws<NumericsArgumentException>("samples", () => KruskalWallisTest.IndependentSamples<double>([[1, 2]]));
        Assert.Throws<NumericsArgumentException>(
            "samples", () => KruskalWallisTest.IndependentSamples(Array.Empty<double[]>()));
        Assert.Throws<NumericsArgumentException>("samples", () => KruskalWallisTest.IndependentSamples<double>([[1, 2], []]));
        Assert.Throws<ArgumentNullException>("samples", () => KruskalWallisTest.IndependentSamples((double[][])null!));
        Assert.Throws<ArgumentNullException>(
            "samples", () => KruskalWallisTest.IndependentSamples((IReadOnlyList<IReadOnlySeries<double>>)null!));
        Assert.Throws<ArgumentNullException>("samples", () => KruskalWallisTest.IndependentSamples(new double[][] { [1], null! }));
    }

    private static void AssertClose(double expected, double actual, double tolerance)
    {
        Assert.True(expected > 0.0);
        Assert.True(
            Math.Abs(actual - expected) <= tolerance * expected,
            FormattableString.Invariant($"Expected {expected:R}, got {actual:R}."));
    }
}
