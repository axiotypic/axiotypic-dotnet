// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

// Core tests the converters. These check them with the options of this library.
public class NaValueJsonConverterTests
{
    private static readonly DateTime s_day = new(2026, 11, 13, 1, 2, 3, DateTimeKind.Utc);

    private static void AssertRoundTrip<T>(T value, string json, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        Assert.Equal(json, JsonSerializer.Serialize(value, options));
        Assert.Equal(value, JsonSerializer.Deserialize<T>(json, options));
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void EverySeriesElementType_RoundTripsAsItsPlainValueOrNull(string optionsName)
    {
        var options = CoverageJson.Options(optionsName);

        AssertRoundTrip<NaValue<bool>>(false, "false", options);
        AssertRoundTrip(NaValue<bool>.Na, "null", options);
        AssertRoundTrip<NaValue<char>>('x', "\"x\"", options);
        AssertRoundTrip(NaValue<char>.Na, "null", options);
        AssertRoundTrip<NaValue<decimal>>(12.50m, "12.50", options);
        AssertRoundTrip(NaValue<decimal>.Na, "null", options);
        AssertRoundTrip<NaValue<string>>("NA", "\"NA\"", options);
        AssertRoundTrip<NaValue<string>>("", "\"\"", options);
        AssertRoundTrip(NaValue<string>.Na, "null", options);
        AssertRoundTrip<NaValue<DateOnly>>(new DateOnly(2024, 2, 29), "\"2024-02-29\"", options);
        AssertRoundTrip(NaValue<DateOnly>.Na, "null", options);
        AssertRoundTrip<NaValue<DateTime>>(s_day, "\"2026-11-13T01:02:03Z\"", options);
        AssertRoundTrip(NaValue<DateTime>.Na, "null", options);
        AssertRoundTrip<NaValue<DateTimeOffset>>(
            new DateTimeOffset(s_day.Ticks, TimeSpan.FromHours(2)), "\"2026-11-13T01:02:03+02:00\"", options);
        AssertRoundTrip(NaValue<DateTimeOffset>.Na, "null", options);
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void Trilean_RoundTripsAsTrueFalseOrNull(string optionsName)
    {
        var options = CoverageJson.Options(optionsName);

        AssertRoundTrip(Trilean.True, "true", options);
        AssertRoundTrip(Trilean.False, "false", options);
        AssertRoundTrip(Trilean.Na, "null", options);
    }
}
