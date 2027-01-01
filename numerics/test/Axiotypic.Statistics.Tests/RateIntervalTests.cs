// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class RateIntervalTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("exact_intervals.json").GetProperty("cases");

    public static TheoryData<string> Cases =>
        [.. s_reference.EnumerateArray().Where(e => e.TryGetProperty("count", out _)).Select(e => e.GetProperty("name").GetString()!)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheExactIntervalMatchesR(string name)
    {
        var entry = ReferenceFile.Find(s_reference, name);
        var (lower, upper) = RateInterval.Exact(
            entry.GetProperty("count").GetInt32(), entry.GetProperty("exposure").GetDouble(),
            entry.GetProperty("level").GetDouble());
        var expected = (Lower: entry.GetProperty("lower").GetDouble(), Upper: entry.GetProperty("upper").GetDouble());
        Assert.Equal(expected.Lower, lower, 1e-12 * expected.Lower);
        Assert.Equal(expected.Upper, upper, 1e-12 * expected.Upper);
    }

    // The limits that the issue asks for, which appear in published tables.
    [Theory]
    [InlineData(0, 0, 3.6889)]
    [InlineData(10, 4.7954, 18.3904)]
    public void TheExactIntervalMatchesPublishedTables(int count, double lower, double upper)
    {
        var interval = RateInterval.Exact(count, exposure: 1);
        Assert.Equal(lower, interval.Lower, 1e-4);
        Assert.Equal(upper, interval.Upper, 1e-4);
    }

    [Theory]
    [InlineData(1, 0.5)]
    [InlineData(4, 0.95)]
    [InlineData(30, 0.999)]
    public void EachLimitLeavesHalfOfTheRestInItsTail(int count, double level)
    {
        const double Exposure = 2.5;
        var (lower, upper) = RateInterval.Exact(count, Exposure, level);
        var tail = (1 - level) / 2;
        Assert.Equal(tail, 1 - Sum(lower * Exposure, 0, count - 1), 1e-13);
        Assert.Equal(tail, Sum(upper * Exposure, 0, count), 1e-13);
    }

    [Theory]
    [InlineData(0.8)]
    [InlineData(0.95)]
    public void TheIntervalContainsTheTrueRateAtLeastAsOftenAsTheLevelSays(double level)
    {
        var intervals = Enumerable.Range(0, 80).Select(count => RateInterval.Exact(count, 1, level)).ToArray();
        var least = 1.0;
        for (var rate = 0.05; rate < 20; rate += 0.05)
        {
            // Fewer than one count in 1e15 is over 79 at these rates.
            var coverage = 0.0;
            for (var count = 0; count < intervals.Length; count++)
            {
                if (intervals[count].Lower <= rate && rate <= intervals[count].Upper)
                    coverage += Sum(rate, count, count);
            }

            least = Math.Min(least, coverage);
        }

        Assert.InRange(least, level - 1e-12, 1 - ((1 - level) / 2));
    }

    [Fact]
    public void ALimitTooLargeForADoubleIsInfinite()
    {
        var (lower, upper) = RateInterval.Exact(0, double.Epsilon);
        Assert.Equal(0, lower);
        Assert.Equal(double.PositiveInfinity, upper);

        var large = RateInterval.Exact(int.MaxValue, double.MaxValue);
        Assert.InRange(large.Lower, 1e-299, large.Upper);
    }

    [Fact]
    public void TheLevelCanApproachZeroAndOne()
    {
        var narrow = RateInterval.Exact(5, 1, double.Epsilon);
        Assert.InRange(narrow.Lower, 4, 5);
        Assert.InRange(narrow.Upper, 5, 6);

        var wide = RateInterval.Exact(5, 1, Math.BitDecrement(1.0));
        Assert.InRange(wide.Lower, double.Epsilon, 0.01);
        Assert.InRange(wide.Upper, 50, 100);
    }

    [Fact]
    public void InvalidArgumentsAreNamed()
    {
        Assert.Throws<ArgumentOutOfRangeException>("count", () => RateInterval.Exact(-1, 1));
        foreach (var exposure in new[] { 0, -1, double.NaN, double.PositiveInfinity })
            Assert.Throws<ArgumentOutOfRangeException>("exposure", () => RateInterval.Exact(1, exposure));
        foreach (var level in new[] { 0, 1, double.NaN })
            Assert.Throws<ArgumentOutOfRangeException>("level", () => RateInterval.Exact(1, 1, level));
    }

    /// <summary>Adds up the probabilities of the counts from one to another, from the formula of the distribution.</summary>
    private static double Sum(double mean, int first, int last)
    {
        var term = Math.Exp(-mean);
        var sum = 0.0;
        for (var count = 0; count <= last; count++)
        {
            if (count > 0)
                term *= mean / count;
            if (count >= first)
                sum += term;
        }

        return sum;
    }
}
