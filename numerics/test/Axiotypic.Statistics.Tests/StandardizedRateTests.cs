// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class StandardizedRateTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("standardized_rates.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_reference);

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheDirectRateMatchesR(string name)
    {
        var entry = ReferenceFile.Find(s_reference, name);
        int[] counts = [.. entry.GetProperty("counts").EnumerateArray().Select(e => e.GetInt32())];
        var result = StandardizedRate.Direct(counts, ReferenceFile.Doubles(entry.GetProperty("populations")),
            ReferenceFile.Doubles(entry.GetProperty("weights")));
        var (lower, upper) = result.GetConfidenceInterval(entry.GetProperty("level").GetDouble());
        Check("rate", result.Rate);
        Check("standardError", result.StandardError);
        Check("lower", lower);
        Check("upper", upper);

        void Check(string field, double actual)
        {
            var expected = entry.GetProperty(field).GetDouble();
            Assert.Equal(expected, actual, 1e-12 * expected);
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 2000)]
    [InlineData(12, 31104)]
    [InlineData(int.MaxValue, 0.3)]
    public void OneGroupHasTheExactIntervalOfItsCount(int count, double population)
    {
        foreach (var level in new[] { 0.5, 0.95, 0.999 })
        {
            var result = StandardizedRate.Direct([count], [population], [7]);
            var expected = RateInterval.Exact(count, population, level);
            var actual = result.GetConfidenceInterval(level);
            Assert.Equal(count / population, result.Rate, 1e-15 * result.Rate);
            Assert.Equal(expected.Lower, actual.Lower, 1e-14 * expected.Lower);
            Assert.Equal(expected.Upper, actual.Upper, 1e-14 * expected.Upper);
        }
    }

    [Fact]
    public void NoEventsLeaveAnUpperLimitFromTheGroupThatAnEventWouldChangeMost()
    {
        var result = StandardizedRate.Direct([0, 0], [100, 50], [1, 3]);
        Assert.Equal(0, result.Rate);
        Assert.Equal(0, result.StandardError);
        var (lower, upper) = result.GetConfidenceInterval();
        Assert.Equal(0, lower);

        // An event in the second group adds 0.75 / 50. The limit for no events is -ln(0.025).
        Assert.Equal(-Math.Log(0.025) * 0.75 / 50, upper, 1e-15);
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e300)]
    public void OnlyTheProportionsOfTheWeightsMatter(double factor)
    {
        int[] counts = [4, 0, 9];
        double[] populations = [120, 40, 700];
        var expected = StandardizedRate.Direct(counts, populations, [2, 1, 5]);
        var actual = StandardizedRate.Direct(counts, populations, [2 * factor, factor, 5 * factor]);
        Assert.Equal(expected.Rate, actual.Rate, 1e-15);
        Assert.Equal(expected.GetConfidenceInterval().Lower, actual.GetConfidenceInterval().Lower, 1e-15);
        Assert.Equal(expected.GetConfidenceInterval().Upper, actual.GetConfidenceInterval().Upper, 1e-15);
    }

    [Fact]
    public void AGroupWithoutWeightChangesNothing()
    {
        var expected = StandardizedRate.Direct([4, 9], [120, 700], [2, 5]);
        var empty = StandardizedRate.Direct([4, 0, 9], [120, 0, 700], [2, 0, 5]);
        var ignored = StandardizedRate.Direct([4, 8, 9], [120, 1e-300, 700], [2, 0, 5]);
        Assert.Equal(expected.Rate, empty.Rate);
        Assert.Equal(expected.Rate, ignored.Rate);
        Assert.Equal(expected.GetConfidenceInterval(), empty.GetConfidenceInterval());
        Assert.Equal(expected.GetConfidenceInterval(), ignored.GetConfidenceInterval());
    }

    [Theory]
    [InlineData(1e-9)]
    [InlineData(1e-200)]
    [InlineData(1e-300)]
    public void EventsInAGroupOfVerySmallWeightKeepTheirDigits(double weight)
    {
        var result = StandardizedRate.Direct([0, 3], [1000, 1000], [1, weight]);
        var (lower, upper) = result.GetConfidenceInterval();
        var share = weight / (1 + weight);
        Assert.Equal(3 * share / 1000, result.Rate, 1e-14 * result.Rate);
        Assert.Equal(Math.Sqrt(3) * share / 1000, result.StandardError, 1e-14 * result.StandardError);

        // The events are all in one group, so its own lower limit applies. The upper limit allows for one in the other.
        var alone = RateInterval.Exact(3, 1000).Lower * share;
        Assert.Equal(alone, lower, 1e-13 * alone);
        Assert.Equal(-Math.Log(0.025) / 1000, upper, 1e-10);
    }

    [Fact]
    public void AShareTooSmallForADoubleCountsAsZero()
    {
        var result = StandardizedRate.Direct([0, 3], [1000, 1000], [1e300, 1e-300]);
        Assert.Equal(0, result.Rate);
        var (lower, upper) = result.GetConfidenceInterval();
        Assert.Equal(0, lower);
        Assert.Equal(-Math.Log(0.025) / 1000, upper, 1e-15);
    }

    [Fact]
    public void ALimitTooLargeForADoubleIsInfinite()
    {
        var result = StandardizedRate.Direct([1], [1e-308], [1]);
        Assert.Equal(1e308, result.Rate, 1e294);
        Assert.InRange(result.GetConfidenceInterval().Lower, 1e306, 1e307);
        Assert.Equal(double.PositiveInfinity, result.GetConfidenceInterval().Upper);
    }

    [Fact]
    public void TheIntervalContainsTheTrueRateAtLeastAsOftenAsTheLevelSays()
    {
        // Two groups whose weights are far from their populations, with expected counts of 2.5 and 4.
        double[] populations = [250, 40];
        double[] weights = [0.6, 0.4];
        double[] means = [2.5, 4];
        var rate = (0.6 * means[0] / 250) + (0.4 * means[1] / 40);
        var coverage = 0.0;
        var first = Math.Exp(-means[0]);
        for (var i = 0; i < 40; i++)
        {
            var second = Math.Exp(-means[1]);
            for (var j = 0; j < 40; j++)
            {
                var (lower, upper) = StandardizedRate.Direct([i, j], populations, weights).GetConfidenceInterval();
                if (lower <= rate && rate <= upper)
                    coverage += first * second;
                second *= means[1] / (j + 1);
            }

            first *= means[0] / (i + 1);
        }

        Assert.InRange(coverage, 0.95, 0.99);
    }

    [Fact]
    public void InvalidGroupsAreNamed()
    {
        Assert.Throws<ArgumentException>("counts", () => StandardizedRate.Direct([], [], []));
        Assert.Throws<ArgumentException>("populations", () => StandardizedRate.Direct([1, 2], [10], [1, 1]));
        Assert.Throws<ArgumentException>("weights", () => StandardizedRate.Direct([1, 2], [10, 10], [1]));
        Assert.Throws<ArgumentOutOfRangeException>("counts", () => StandardizedRate.Direct([1, -2], [10, 10], [1, 1]));
        Assert.Throws<ArgumentOutOfRangeException>("weights", () => StandardizedRate.Direct([1, 2], [10, 10], [0, 0]));
        foreach (var value in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                "populations", () => StandardizedRate.Direct([1, 2], [10, value], [1, 1]));
            Assert.Throws<ArgumentOutOfRangeException>(
                "weights", () => StandardizedRate.Direct([1, 2], [10, 10], [1, value]));
        }

        var result = StandardizedRate.Direct([1], [10], [1]);
        foreach (var level in new[] { 0, 1, double.NaN })
            Assert.Throws<ArgumentOutOfRangeException>("level", () => result.GetConfidenceInterval(level));
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(2, 0, 0)]
    [InlineData(0, 5e-324, 1)]
    public void AGroupNeedsEnoughPopulationForItsWeightAndEvents(int count, double population, double weight)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            "populations", () => StandardizedRate.Direct([1, count], [10, population], [1, weight]));
        Assert.Contains("index 1", error.Message, StringComparison.Ordinal);
    }
}
