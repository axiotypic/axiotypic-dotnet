// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values;

public class AgeInMonthsTests
{
    [Fact]
    public void Constructor_sets_total_months()
    {
        var age = new AgeInMonths(1);
        Assert.Equal(1, age.TotalMonths);
    }

    [Fact]
    public void Constructor_sets_total_months_from_year()
    {
        var age = new AgeInMonths(1, 0);
        Assert.Equal(12, age.TotalMonths);
    }

    [Theory]
    [InlineData(1, 0, "1:0")]
    [InlineData(0, 1, "0:1")]
    [InlineData(0, 13, "1:1")]
    [InlineData(10, 24, "12:0")]
    [InlineData(178956970, 0, "178956970:0")]
    [InlineData(-178956970, 0, "-178956970:0")]
    [InlineData(0, int.MaxValue, "178956970:7")]
    [InlineData(0, int.MinValue, "-178956970:-8")]
    public void ToString_outputs_correct_format(int years, int months, string expected)
    {
        var age = new AgeInMonths(years, months);
        Assert.Equal(expected, age.ToString(null, CultureInfo.InvariantCulture));
        Assert.Equal(age, AgeInMonths.Parse(age.ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture));
    }

    [Theory]
    [InlineData("0:1", 1)]
    [InlineData("1:0", 12)]
    [InlineData("10:1", 121)]
    [InlineData("-500:1", -5999)]
    public void Parse_parses_correctly(string value, int expectedTotalMonths)
    {
        var age = AgeInMonths.Parse(value, CultureInfo.InvariantCulture);
        Assert.Equal(expectedTotalMonths, age.TotalMonths);
    }

    [Theory]
    [InlineData("178956970:7", int.MaxValue)]
    [InlineData("-178956970:-8", int.MinValue)]
    [InlineData("178956971:-5", int.MaxValue)]
    public void Parse_accepts_total_month_limits(string value, int expectedTotalMonths)
    {
        Assert.True(AgeInMonths.TryParse(value, CultureInfo.InvariantCulture, out var age));
        Assert.Equal(expectedTotalMonths, age.TotalMonths);
        Assert.Equal(age, AgeInMonths.Parse(age.ToString(CultureInfo.CurrentCulture), null));
    }

    [Theory]
    [InlineData("178956970:8")]
    [InlineData("-178956970:-9")]
    [InlineData("2147483647:0")]
    [InlineData("-2147483648:0")]
    public void Parse_rejects_total_month_overflow(string value)
    {
        Assert.False(AgeInMonths.TryParse(value, CultureInfo.InvariantCulture, out var age));
        Assert.Equal(default, age);
        _ = Assert.Throws<FormatException>(() => AgeInMonths.Parse(value, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Parse_rejects_null_characters_in_either_part()
    {
        Assert.False(AgeInMonths.TryParse("1\0:2", out _));
        Assert.False(AgeInMonths.TryParse("1:2\0", out _));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AgeInMonths>("\"1:2\\u0000\""));
    }

    [Fact]
    public void Arithmetic_rejects_overflow_and_allows_canceling_components()
    {
        _ = Assert.Throws<OverflowException>(() => new AgeInMonths(int.MaxValue, 0));
        _ = Assert.Throws<OverflowException>(() => new AgeInMonths(int.MinValue, 0));
        _ = Assert.Throws<OverflowException>(() => new AgeInMonths(int.MaxValue).AddMonths(1));
        _ = Assert.Throws<OverflowException>(() => new AgeInMonths(int.MinValue).AddMonths(-1));
        _ = Assert.Throws<OverflowException>(() => new AgeInMonths(0).AddYears(int.MaxValue));
        Assert.Equal(int.MaxValue, new AgeInMonths(178956971, -5).TotalMonths);
        Assert.Equal(int.MaxValue, new AgeInMonths(-5).AddYears(178956971).TotalMonths);
    }

    [Fact]
    public void ToString_honors_long_negative_signs()
    {
        var provider = new NumberFormatInfo { NegativeSign = "minus" };
        var age = new AgeInMonths(int.MinValue);

        var text = age.ToString(null, provider);

        Assert.Equal("minus178956970:minus8", text);
        Assert.Equal(age, AgeInMonths.Parse(text, provider));
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var age = new AgeInMonths(1, 2);
        var json = JsonSerializer.Serialize(age);
        var age2 = JsonSerializer.Deserialize<AgeInMonths>(json);
        Assert.Equal(age, age2);

        var minAge = new AgeInMonths(int.MinValue);
        var minJson = JsonSerializer.Serialize(minAge);
        Assert.Equal("\"-178956970:-8\"", minJson);
        Assert.Equal(minAge, JsonSerializer.Deserialize<AgeInMonths>(minJson));

        var maxLenAge = new AgeInMonths(-100_000_000, -11);
        Assert.Equal("-100000000:-11", maxLenAge.ToString(null, CultureInfo.InvariantCulture));
        var maxLenJson = JsonSerializer.Serialize(maxLenAge);
        Assert.Equal("\"-100000000:-11\"", maxLenJson);
        Assert.Equal(maxLenAge, JsonSerializer.Deserialize<AgeInMonths>(maxLenJson));
    }
}
