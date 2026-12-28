// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Compares forecasts of values of very mixed sizes with mpmath.</summary>
public sealed class ExtremeRangeReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("extreme_ranges.json").GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    [Fact]
    public void TheFileHoldsEveryCase()
    {
        string[] chosen =
        [
            "small_value_between_two_that_cancel",
            "two_sizes_that_cancel",
            "small_change_beside_a_large_value",
            "large_values_that_fit",
            "only_one_end_fits",
            "change_too_large",
            "part_of_the_sum_is_too_large",
            "smallest_change",
            "smallest_values",
            "tiny_level",
            "tiniest_level",
            "level_next_to_one",
            "level_next_to_one_with_one_change",
            "level_below_the_switch",
            "level_above_the_switch",
            "level_below_one_half",
            "level_of_one_half",
        ];

        Assert.Equal(
            chosen.Concat(Enumerable.Range(0, 60).Select(i => $"random_{i}")),
            s_cases.EnumerateArray().Select(c => c.GetProperty("name").GetString()));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void TheTotalAndItsRangeMatchTheReference(string name)
    {
        var expected = ReferenceFile.Find(s_cases, name);
        double[] history = [.. expected.GetProperty("history").EnumerateArray().Select(Parse)];

        var total = Forecasters.LastSeason(expected.GetProperty("season").GetInt32())
            .Fit(history)
            .Forecast(expected.GetProperty("horizon").GetInt32())
            .Total;
        var level = Parse(expected.GetProperty("level"));
        Assert.True(total.TryGetInterval(level, out var interval));
        Assert.Equal(total.GetInterval(level), interval);

        // Each sum is rounded once, so the point is exact.
        Assert.Equal(Parse(expected.GetProperty("total")), total.Point);
        var reach = Math.Min(Parse(expected.GetProperty("reach")), double.MaxValue);
        AssertEnd(Parse(expected.GetProperty("lower")), interval.Lower, reach);
        AssertEnd(Parse(expected.GetProperty("upper")), interval.Upper, reach);
    }

    /// <summary>Allows four units in the last place and a relative 1e-12 of the reach, as set before the comparison.</summary>
    private static void AssertEnd(double expected, double actual, double reach)
    {
        if (double.IsInfinity(expected))
        {
            Assert.Equal(expected, actual);
            return;
        }

        var allowed = (4 * (Math.BitIncrement(Math.Abs(expected)) - Math.Abs(expected))) + (1e-12 * reach);
        Assert.True(Math.Abs(actual - expected) <= allowed, $"The end is {actual:R}, not {expected:R} within {allowed}.");
    }

    private static double Parse(JsonElement text) => double.Parse(text.GetString()!, CultureInfo.InvariantCulture);
}
