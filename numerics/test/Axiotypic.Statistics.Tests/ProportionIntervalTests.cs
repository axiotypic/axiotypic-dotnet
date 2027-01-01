// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class ProportionIntervalTests
{
    private const double Critical = 1.959963984540054;

    private static readonly JsonElement s_exact = ReferenceFile.Load("exact_intervals.json").GetProperty("cases");

    public static TheoryData<string> ExactCases =>
        [.. s_exact.EnumerateArray().Where(e => e.TryGetProperty("trials", out _)).Select(e => e.GetProperty("name").GetString()!)];

    [Theory]
    [MemberData(nameof(ExactCases))]
    public void ClopperPearsonMatchesR(string name)
    {
        var entry = ReferenceFile.Find(s_exact, name);
        var (lower, upper) = ProportionInterval.ClopperPearson(
            entry.GetProperty("successes").GetInt32(), entry.GetProperty("trials").GetInt32(),
            entry.GetProperty("level").GetDouble());
        var expected = (Lower: entry.GetProperty("lower").GetDouble(), Upper: entry.GetProperty("upper").GetDouble());
        Assert.Equal(expected.Lower, lower, 1e-12 * expected.Lower);
        Assert.Equal(expected.Upper, upper, 1e-12 * expected.Upper);
    }

    [Fact]
    public void ClopperPearsonMatchesThePublishedLimitWithNoSuccesses()
    {
        // The upper limit solves (1 - p)^10 = 0.025.
        var (lower, upper) = ProportionInterval.ClopperPearson(0, 10);
        Assert.Equal(0, lower);
        Assert.Equal(0.3085, upper, 1e-4);
        Assert.Equal(1 - Math.Pow(0.025, 0.1), upper, 1e-14);
    }

    // The README gives these percentages for a level of 95%.
    [Theory]
    [InlineData(10, 95.4, 83, 98.4, 96.1)]
    [InlineData(50, 95.2, 84, 96.9, 95.1)]
    public void OnlyClopperPearsonAlwaysContainsTheProbabilityAsOftenAsTheLevelSays(
        int trials, double wilsonAverage, double wilsonLeast, double exactAverage, double exactLeast)
    {
        var wilson = Coverage(ProportionInterval.Wilson);
        var exact = Coverage(ProportionInterval.ClopperPearson);
        Assert.Equal(wilsonAverage, 100 * wilson.Average, 0.05);
        Assert.Equal(wilsonLeast, 100 * wilson.Least, 0.5);
        Assert.Equal(exactAverage, 100 * exact.Average, 0.05);
        Assert.Equal(exactLeast, 100 * exact.Least, 0.05);

        (double Average, double Least) Coverage(Func<int, int, double, (double Lower, double Upper)> method)
        {
            var intervals = Enumerable.Range(0, trials + 1).Select(count => method(count, trials, 0.95)).ToArray();

            // Coverage falls suddenly where an interval ends, so look just beside each end for the smallest.
            double[] ends = [.. intervals.SelectMany(static i => new[] { i.Lower, i.Upper }).Where(static p => p is > 1e-9 and < 1)];
            var least = ends.Min(p => Math.Min(At(p * (1 - 1e-9)), At(p * (1 + 1e-9))));
            return (Enumerable.Range(0, 1000).Average(step => At((step + 0.5) / 1000)), least);

            double At(double p)
            {
                var probability = Math.Pow(1 - p, trials);
                var coverage = 0.0;
                for (var count = 0; count <= trials; count++)
                {
                    if (intervals[count].Lower <= p && p <= intervals[count].Upper)
                        coverage += probability;
                    probability *= (double)(trials - count) / (count + 1) * (p / (1 - p));
                }

                return coverage;
            }
        }
    }

    [Fact]
    public void ClopperPearsonIsWiderThanWilsonForManyCounts()
    {
        for (var successes = 0; successes <= 40; successes++)
        {
            var exact = ProportionInterval.ClopperPearson(successes, 40);
            var wilson = ProportionInterval.Wilson(successes, 40);
            Assert.True(exact.Upper - exact.Lower > wilson.Upper - wilson.Lower);

            // Exchanging success and failure reflects the interval.
            var mirrored = ProportionInterval.ClopperPearson(40 - successes, 40);
            Assert.Equal(1 - exact.Upper, mirrored.Lower, 1e-14);
        }
    }

    [Fact]
    public void ClopperPearsonHandlesTheLargestCountsAndLevels()
    {
        var level = Math.BitDecrement(1.0);
        var (lower, upper) = ProportionInterval.ClopperPearson(1, int.MaxValue, level);
        Assert.True(lower > 0 && lower < upper && upper < 1);
        var all = ProportionInterval.ClopperPearson(int.MaxValue, int.MaxValue);
        Assert.Equal(1, all.Upper);
        Assert.Equal(Math.Log(0.025) / int.MaxValue, all.Lower - 1, 1e-15);
        var narrow = ProportionInterval.ClopperPearson(3, 10, double.Epsilon);
        Assert.True(narrow.Lower < 0.3 && 0.3 < narrow.Upper);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 10)]
    [InlineData(3, 10)]
    [InlineData(10, 10)]
    [InlineData(9, 1000)]
    [InlineData(1, int.MaxValue)]
    public void C02WilsonLimitsInvertTheScoreInequality(int successes, int trials)
    {
        var (lower, upper) = ProportionInterval.Wilson(successes, trials);
        var estimate = (double)successes / trials;
        Assert.InRange(lower, 0, estimate);
        Assert.InRange(upper, estimate, 1);
        // Bisect on either side of the estimate, independently of the quadratic formula.
        Assert.Equal(Boundary(0), lower, 1e-14);
        Assert.Equal(Boundary(1), upper, 1e-14);

        double Boundary(double outside)
        {
            var inside = estimate;
            for (var i = 0; i < 100; i++)
            {
                var p = (inside + outside) / 2;
                var score = successes - trials * p;
                if (score * score <= Critical * Critical * trials * p * (1 - p))
                    inside = p;
                else
                    outside = p;
            }

            return inside;
        }
    }

    [Fact]
    public void C02WaldDoesNotClipAndLogitUsesSuccessesAndFailures()
    {
        var wald = ProportionInterval.Wald(3, 10);
        Assert.Equal(0.015974234910674623, wald.Lower, 1e-12);
        Assert.Equal(0.5840257650893254, wald.Upper, 1e-12);
        Assert.True(ProportionInterval.Wald(1, 10).Lower < 0);
        Assert.True(ProportionInterval.Wald(9, 10).Upper > 1);
        var logit = ProportionInterval.Logit(3, 10);
        Assert.Equal(0.09976831557167733, logit.Lower, 1e-12);
        Assert.Equal(0.6236819273451222, logit.Upper, 1e-12);
        var mirrored = ProportionInterval.Logit(7, 10);
        Assert.Equal(1 - logit.Upper, mirrored.Lower, 1e-12);
        Assert.Equal(1 - logit.Lower, mirrored.Upper, 1e-12);
    }

    [Fact]
    public void C02EndpointsKeepTheThreeConventionsDistinct()
    {
        Assert.Equal((0.0, 0.0), ProportionInterval.Wald(0, 10));
        Assert.Equal((1.0, 1.0), ProportionInterval.Wald(10, 10));
        var none = ProportionInterval.Wilson(0, 10);
        var all = ProportionInterval.Wilson(10, 10);
        Assert.Equal(0, none.Lower);
        Assert.Equal(1, all.Upper);
        Assert.Equal(0.2775327998628892, none.Upper, 1e-12);
        Assert.Equal(1 - none.Upper, all.Lower, 1e-12);
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.Logit(0, 10));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.Logit(10, 10));
    }

    [Fact]
    public void TheLevelCanApproachOneWithoutRoundingTheNormalQuantileToInfinity()
    {
        var level = Math.BitDecrement(1.0);
        var limits = ProportionInterval.Wilson(1, int.MaxValue, level);
        Assert.True(limits.Lower > 0 && limits.Upper < 1);
        Assert.True(ProportionInterval.Logit(1, int.MaxValue, level).Lower > 0);
        Assert.True(double.IsFinite(ProportionInterval.Wald(1, int.MaxValue, level).Lower));
        Assert.True(ProportionInterval.Wilson(3, 10, 0.9).Lower > ProportionInterval.Wilson(3, 10, 0.95).Lower);
    }

    [Fact]
    public void InvalidCountsAndLevelsNameTheArgument()
    {
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => ProportionInterval.Wald(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.Wilson(-1, 2));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.Logit(3, 2));
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => ProportionInterval.ClopperPearson(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.ClopperPearson(-1, 2));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.ClopperPearson(3, 2));
        foreach (var level in new[] { 0, 1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => ProportionInterval.Wald(1, 2, level));
            Assert.Throws<ArgumentOutOfRangeException>("level", () => ProportionInterval.Wilson(1, 2, level));
            Assert.Throws<ArgumentOutOfRangeException>("level", () => ProportionInterval.Logit(1, 2, level));
            Assert.Throws<ArgumentOutOfRangeException>("level", () => ProportionInterval.ClopperPearson(1, 2, level));
        }
    }
}
