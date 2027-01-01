// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values;

public class DateMonthOnlyTests
{
    [Fact]
    public void Constructor_normalizes_date_to_start_of_month()
    {
        var month = new DateMonthOnly(new DateOnly(2024, 2, 29));

        Assert.Equal(new DateOnly(2024, 2, 1), month.StartOfMonth);
        Assert.Equal(2024, month.Year);
        Assert.Equal(2, month.Month);
    }

    [Theory]
    [InlineData(1, 1, "0001-01")]
    [InlineData(1, 12, "0001-12")]
    [InlineData(2, 1, "0002-01")]
    [InlineData(2023, 2, "2023-02")]
    [InlineData(2024, 2, "2024-02")]
    [InlineData(2024, 12, "2024-12")]
    [InlineData(9999, 1, "9999-01")]
    [InlineData(9999, 12, "9999-12")]
    public void Constructor_takes_a_year_and_month(int year, int month, string expected)
    {
        var value = new DateMonthOnly(year, month);

        Assert.Equal(year, value.Year);
        Assert.Equal(month, value.Month);
        Assert.Equal(new DateOnly(year, month, 1), value.StartOfMonth);
        Assert.Equal(expected, value.ToString());
        Assert.Equal(new DateMonthOnly(new DateOnly(year, month, DateTime.DaysInMonth(year, month))), value);
    }

    [Fact]
    public void Constructor_reaches_the_minimum_and_maximum()
    {
        Assert.Equal(DateMonthOnly.MinValue, new DateMonthOnly(1, 1));
        Assert.Equal(default, new DateMonthOnly(1, 1));
        Assert.Equal(DateMonthOnly.MaxValue, new DateMonthOnly(9999, 12));
    }

    [Theory]
    [InlineData(0, 1, "year")]
    [InlineData(-1, 1, "year")]
    [InlineData(int.MinValue, 1, "year")]
    [InlineData(10000, 1, "year")]
    [InlineData(int.MaxValue, 1, "year")]
    [InlineData(2024, 0, "month")]
    [InlineData(2024, -1, "month")]
    [InlineData(2024, int.MinValue, "month")]
    [InlineData(2024, 13, "month")]
    [InlineData(2024, int.MaxValue, "month")]
    [InlineData(0, 0, "year")]
    public void Constructor_names_the_part_that_is_out_of_range(int year, int month, string parameter)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(parameter, () => new DateMonthOnly(year, month));
    }

    [Theory]
    [InlineData(1, 1, 13, 0)]
    [InlineData(1, 12, 24, 11)]
    [InlineData(2, 1, 25, 12)]
    [InlineData(2024, 2, 24290, 24277)]
    [InlineData(9999, 12, 120000, 119987)]
    public void TotalMonths_starts_at_13_and_the_months_since_the_minimum_at_zero(
        int year, int month, int totalMonths, int monthsSinceMinimum)
    {
        var value = new DateMonthOnly(year, month);

        Assert.Equal(totalMonths, value.TotalMonths);
        Assert.Equal(monthsSinceMinimum, (value - DateMonthOnly.MinValue).TotalMonths);
        Assert.Equal(value, DateMonthOnly.MinValue.AddMonths(monthsSinceMinimum));
    }

    [Fact]
    public void Parse_empty_span_fails()
    {
        _ = Assert.Throws<FormatException>(() => DateMonthOnly.Parse([], null));
    }

    [Fact]
    public void Parse_empty_string_fails()
    {
        _ = Assert.Throws<FormatException>(() => DateMonthOnly.Parse("", null));
    }

    [Fact]
    public void Parse_null_string_fails()
    {
        _ = Assert.Throws<ArgumentNullException>(() => DateMonthOnly.Parse(null!, null));
    }

    [Theory]
    [InlineData("2023-01")]
    [InlineData("2023-05-06")]
    [InlineData("9090-11")]
    public void Parse_valid_values_succeeds(string value)
    {
        _ = DateMonthOnly.Parse(value, CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("2023-01", "2023-01")]
    [InlineData("2023-05-06", "2023-05")]
    [InlineData("2001-1", "2001-01")]
    [InlineData("2001-1-1", "2001-01")]
    [InlineData("9090-11", "9090-11")]
    public void ToString_outputs_expected_format(string value, string expected)
    {
        var month = DateMonthOnly.Parse(value, CultureInfo.InvariantCulture);
        var str = month.ToString();
        Assert.Equal(expected, str);
    }

    [Theory]
    [InlineData("2023-01", "2022-01", 12)]
    [InlineData("2023-01", "2023-01", 0)]
    [InlineData("2022-01", "2023-01", -12)]
    [InlineData("2023-01", "2023-07", -6)]
    public void Subtraction_operator_returns_difference_in_months(string a, string b, int expectedDif)
    {
        var value = DateMonthOnly.Parse(a, CultureInfo.InvariantCulture) - DateMonthOnly.Parse(b, CultureInfo.InvariantCulture);
        Assert.Equal(expectedDif, value.TotalMonths);
    }

    [Fact]
    public void Deconstruct_returns_year_and_month()
    {
        var month = DateMonthOnly.Parse("2024-02", CultureInfo.InvariantCulture);

        var (year, monthNumber) = month;

        Assert.Equal(2024, year);
        Assert.Equal(2, monthNumber);
    }

    [Fact]
    public void FromDateTimeOffset_uses_offset_date_year_and_month()
    {
        var date = new DateTimeOffset(2024, 12, 31, 23, 30, 0, TimeSpan.FromHours(-8));

        var month = DateMonthOnly.FromDateTimeOffset(date);

        Assert.Equal(new DateOnly(2024, 12, 1), month.StartOfMonth);
    }

    [Fact]
    public void AddMonths_and_AddYears_return_normalized_months()
    {
        var month = DateMonthOnly.Parse("2024-01", CultureInfo.InvariantCulture);

        Assert.Equal("2024-03", month.AddMonths(2).ToString());
        Assert.Equal("2025-01", month.AddYears(1).ToString());
    }

    [Fact]
    public void Comparison_operators_compare_start_of_month()
    {
        var earlier = DateMonthOnly.Parse("2024-01", CultureInfo.InvariantCulture);
        var later = DateMonthOnly.Parse("2024-02", CultureInfo.InvariantCulture);

        Assert.True(earlier < later);
        Assert.True(earlier <= later);
        Assert.True(later > earlier);
        Assert.True(later >= earlier);
        Assert.True(earlier <= DateMonthOnly.Parse("2024-01", CultureInfo.InvariantCulture));
        Assert.True(later >= DateMonthOnly.Parse("2024-02", CultureInfo.InvariantCulture));
    }

    // These cultures use a calendar other than the Gregorian one by default.
    [Theory]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    public void Default_format_ignores_culture_and_round_trips(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var month = new DateMonthOnly(new(2024, 2, 1));
        Span<char> buffer = stackalloc char[7];

        Assert.Equal("2024-02", month.ToString(null, culture));
        Assert.True(month.TryFormat(buffer, out var written, [], culture));
        Assert.Equal("2024-02", buffer[..written].ToString());
        Assert.Equal(month, DateMonthOnly.Parse("2024-02", culture));
        Assert.True(DateMonthOnly.TryParse("2024-02", culture, out var parsed));
        Assert.Equal(month, parsed);
    }

    [Fact]
    public void Explicit_format_and_other_text_use_culture()
    {
        var thai = CultureInfo.GetCultureInfo("th-TH");
        var month = new DateMonthOnly(new(2024, 2, 1));

        Assert.Equal("2567-02", month.ToString("yyyy-MM", thai));
        Assert.Equal(month, DateMonthOnly.Parse("29/2/2567", thai));
        Assert.Equal(month, DateMonthOnly.Parse("2024-02-29T10:00:00", thai));
    }

    [Theory]
    [InlineData("2024-01-31T23:59:59.99999999", 1)]
    [InlineData("2024-02-29T24:00:00", 2)]
    [InlineData("2024-12-31T24:00", 12)]
    [InlineData("2024-02-01T00:00:00", 2)]
    [InlineData("2024-02-01T00:24:00", 2)]
    [InlineData("2024-02-01T23:59:59.9999999", 2)]
    public void Timestamp_keeps_the_written_month_in_text_and_json(string text, int month)
    {
        var expected = new DateMonthOnly(new DateOnly(2024, month, 1));
        Assert.True(DateMonthOnly.TryParse(text, CultureInfo.InvariantCulture, out var result));
        Assert.Equal(expected, result);
        Assert.Equal(expected, JsonSerializer.Deserialize<DateMonthOnly>(JsonSerializer.Serialize(text)));
    }

    [Fact]
    public void Timestamp_outside_the_calendar_range_still_requires_a_four_digit_year()
    {
        var format = new CultureInfo("ar-SA").DateTimeFormat;
        format.Calendar = new UmAlQuraCalendar();

        Assert.False(DateMonthOnly.TryParse("999-01-01T00:00:00", format, out _));
        Assert.True(DateMonthOnly.TryParse("0999-01-01T00:00:00", format, out var result));
        Assert.Equal(999, result.Year);
    }

    [Theory]
    [InlineData("5/6")]
    [InlineData("6 May")]
    [InlineData("05/06/24")]
    [InlineData("24-05-06")]
    [InlineData("24-05")]
    public void Parse_without_four_digit_year_fails(string value)
    {
        Assert.False(DateMonthOnly.TryParse(value, CultureInfo.InvariantCulture, out _));
        Assert.False(DateMonthOnly.TryParse(value.AsSpan(), CultureInfo.InvariantCulture, out _));
        _ = Assert.Throws<FormatException>(() => DateMonthOnly.Parse(value, CultureInfo.InvariantCulture));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DateMonthOnly>($"\"{value}\""));
    }

    [Fact]
    public void Parse_rejects_null_characters()
    {
        Assert.False(DateMonthOnly.TryParse("2024-05\0", CultureInfo.InvariantCulture, out _));
        Assert.False(DateMonthOnly.TryParse("2024-05-31T24:00\0", CultureInfo.InvariantCulture, out _));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DateMonthOnly>("\"2024-05\\u0000\""));
    }

    [Fact]
    public void TryFormat_WithShortBuffer_ShouldReturnFalse()
    {
        var month = DateMonthOnly.Parse("2024-02", CultureInfo.InvariantCulture);
        Span<char> buffer = stackalloc char[6];

        var success = month.TryFormat(buffer, out var charsWritten);

        Assert.False(success);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void ToString_WithNullOrEmptyFormat_UsesDefaultFormat()
    {
        var month = DateMonthOnly.Parse("2024-02", CultureInfo.InvariantCulture);

        Assert.Equal("2024-02", month.ToString(null, CultureInfo.InvariantCulture));
        Assert.Equal("2024-02", month.ToString(string.Empty, CultureInfo.InvariantCulture));
    }

    // The default format ignores the culture, so the general format must too. The last three cultures use a calendar
    // other than the Gregorian one by default.
    [Theory]
    [InlineData("")]
    [InlineData("en-US")]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    public void General_format_gives_the_default_text(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var month = new DateMonthOnly(new(2026, 12, 29));
        Span<char> buffer = stackalloc char[7];

        Assert.Equal("2026-12", month.ToString("G", culture));
        Assert.Equal("2026-12", string.Create(culture, $"{month:G}"));
        Assert.Equal("2026-12", string.Format(culture, "{0:G}", month));

        Assert.True(month.TryFormat(buffer, out var written, "G", culture));
        Assert.Equal(7, written);
        Assert.Equal("2026-12", buffer.ToString());

        Assert.False(month.TryFormat(buffer[..6], out written, "G", culture));
        Assert.Equal(0, written);
    }

    // The case of a letter can change the meaning of a date format, so g is not another way to write G.
    [Theory]
    [InlineData("g")]
    [InlineData("s")]
    [InlineData("t")]
    public void Unsupported_format_throws(string format)
    {
        var month = new DateMonthOnly(new(2026, 12, 29));

        _ = Assert.Throws<FormatException>(() => month.ToString(format, CultureInfo.InvariantCulture));
        _ = Assert.Throws<FormatException>(
            () => month.TryFormat(new char[40], out _, format, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("d", "12/01/2026")]
    [InlineData("D", "Tuesday, 01 December 2026")]
    [InlineData("o", "2026-12-01")]
    [InlineData("y", "2026 December")]
    [InlineData("yyyy", "2026")]
    [InlineData("%g", "A.D.")]
    [InlineData("GG", "GG")]
    public void Other_formats_apply_to_the_first_day_of_the_month(string format, string expected)
    {
        var month = new DateMonthOnly(new(2026, 12, 29));
        Span<char> buffer = stackalloc char[40];

        Assert.Equal(expected, month.ToString(format, CultureInfo.InvariantCulture));
        Assert.True(month.TryFormat(buffer, out var written, format, CultureInfo.InvariantCulture));
        Assert.Equal(expected, buffer[..written].ToString());
    }
}
