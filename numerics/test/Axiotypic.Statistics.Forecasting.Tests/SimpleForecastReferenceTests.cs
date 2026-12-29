// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Compares the simple forecasts with statsmodels and StatsForecast.</summary>
public sealed class SimpleForecastReferenceTests
{
    // Set before the comparison. The generator requires the two programs to agree to the same relative error.
    private const double Tolerance = 1e-9;

    private static readonly string[] s_names =
    [
        "last_value",
        "last_value_short",
        "last_value_missing",
        "last_season_months",
        "last_season_part_of_a_year",
        "last_season_missing",
        "last_season_quarters",
    ];

    private static readonly JsonElement s_file = ReferenceFile.Load("simple_forecasts.json");

    public static TheoryData<string> Names => [.. s_names];

    [Fact]
    public void TheFileHoldsEveryCase()
    {
        Assert.Equal(s_names, s_file.GetProperty("cases").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ForecastsAndRangesMatchTheReference(string name)
    {
        var expected = ReferenceFile.Find(s_file.GetProperty("cases"), name);
        var level = s_file.GetProperty("level").GetDouble();
        var season = expected.GetProperty("season").GetInt32();
        double[] history =
        [
            .. expected.GetProperty("history").EnumerateArray()
                .Select(v => v.ValueKind == JsonValueKind.Null ? double.NaN : v.GetDouble()),
        ];
        var points = ReferenceFile.Doubles(expected.GetProperty("points"));
        var method = season == 1 ? Forecasters.LastValue() : Forecasters.LastSeason(season);

        var forecast = method.Fit(history).Forecast(points.Length);

        var intervals = expected.GetProperty("intervals").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        Assert.Equal(points.Length, intervals.Length);
        for (var i = 0; i < points.Length; i++)
        {
            AssertClose(points[i], intervals[i], forecast.Periods[i], level);
        }

        AssertClose(
            expected.GetProperty("total").GetDouble(),
            ReferenceFile.Doubles(expected.GetProperty("totalInterval")),
            forecast.Total,
            level);
    }

    private static void AssertClose(double point, double[] interval, ForecastValue actual, double level)
    {
        var (lower, upper) = actual.GetInterval(level);
        var allowed = Tolerance * Math.Abs(point);

        Assert.True(interval[0] < point && point < interval[1]);
        Assert.Equal(point, actual.Point, allowed);
        Assert.Equal(interval[0], lower, allowed);
        Assert.Equal(interval[1], upper, allowed);
    }
}
