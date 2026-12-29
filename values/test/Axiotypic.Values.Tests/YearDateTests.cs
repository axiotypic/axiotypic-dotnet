// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values;

public class YearDateTests
{
    // ------------------------------------------------------------------
    //  Construction
    // ------------------------------------------------------------------

    [Fact]
    public void Default_is_empty()
    {
        YearDate value = default;
        Assert.Equal(YearDate.Empty, value);
    }

    [Fact]
    public void Construct_with_year_only()
    {
        var yd = new YearDate(2024);
        Assert.Equal(2024, yd.Year);
        Assert.True(yd.HasYearOnly);
        Assert.False(yd.HasDayAndMonth);
        Assert.Null(yd.Month);
        Assert.Null(yd.Day);
        Assert.Null(yd.DayNumber);
        Assert.Null(yd.DayOfWeek);
        Assert.Null(yd.DayOfYear);
    }

    [Fact]
    public void Construct_with_year_month_day()
    {
        var yd = new YearDate(2024, 3, 15);
        Assert.Equal(2024, yd.Year);
        Assert.Equal(3, yd.Month);
        Assert.Equal(15, yd.Day);
        Assert.True(yd.HasDayAndMonth);
        Assert.False(yd.HasYearOnly);
        _ = Assert.NotNull(yd.DayNumber);
        _ = Assert.NotNull(yd.DayOfWeek);
        _ = Assert.NotNull(yd.DayOfYear);
    }

    [Fact]
    public void Construct_with_DateOnly()
    {
        var date = new DateOnly(2024, 6, 1);
        var yd = new YearDate(date);
        Assert.Equal(2024, yd.Year);
        Assert.Equal(6, yd.Month);
        Assert.Equal(1, yd.Day);
        Assert.True(yd.HasDayAndMonth);
    }

    [Fact]
    public void Construct_with_DateTime()
    {
        var dt = new DateTime(2024, 12, 25, 14, 30, 0);
        var yd = new YearDate(dt);
        Assert.Equal(2024, yd.Year);
        Assert.Equal(12, yd.Month);
        Assert.Equal(25, yd.Day);
        Assert.True(yd.HasDayAndMonth);
    }

    [Fact]
    public void Construct_with_invalid_year_throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new YearDate(0));
    }

    [Fact]
    public void Construct_with_invalid_month_throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new YearDate(2024, 13, 1));
    }

    [Fact]
    public void Construct_with_invalid_day_throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new YearDate(2024, 2, 30));
    }

    // ------------------------------------------------------------------
    //  Conversions
    // ------------------------------------------------------------------

    [Fact]
    public void ToDateOnly_returns_underlying_date()
    {
        var yd = new YearDate(2024, 7, 4);
        var date = yd.ToDateOnly();
        Assert.Equal(new DateOnly(2024, 7, 4), date);
    }

    [Fact]
    public void ToDateTime_returns_date_at_midnight()
    {
        var yd = new YearDate(2024, 7, 4);
        var dt = yd.ToDateTime();
        Assert.Equal(new DateTime(2024, 7, 4, 0, 0, 0), dt);
    }

    [Fact]
    public void ToDateOnly_year_only_returns_jan_1()
    {
        var yd = new YearDate(2024);
        var date = yd.ToDateOnly();
        Assert.Equal(new DateOnly(2024, 1, 1), date);
    }

    // ------------------------------------------------------------------
    //  Formatting
    // ------------------------------------------------------------------

    [Fact]
    public void ToString_full_date_formats_as_iso()
    {
        var yd = new YearDate(2024, 3, 15);
        Assert.Equal("2024-03-15", yd.ToString());
    }

    [Fact]
    public void ToString_year_only_formats_as_four_digit_year()
    {
        var yd = new YearDate(2024);
        Assert.Equal("2024", yd.ToString());
    }

    [Fact]
    public void ToString_year_only_pads_to_four_digits()
    {
        var yd = new YearDate(42);
        Assert.Equal("0042", yd.ToString());
    }

    [Fact]
    public void ToString_with_long_format_succeeds()
    {
        var yd = new YearDate(2024, 9, 18);
        var formatted = yd.ToString("dddd, dd MMMM yyyy 'extra-long-literal-suffix'", CultureInfo.InvariantCulture);
        Assert.Equal("Wednesday, 18 September 2024 extra-long-literal-suffix", formatted);
    }

    [Fact]
    public void TryFormat_full_date_to_span()
    {
        var yd = new YearDate(2024, 1, 9);
        Span<char> buffer = stackalloc char[20];
        Assert.True(yd.TryFormat(buffer, out var written, [], CultureInfo.InvariantCulture));
        Assert.Equal("2024-01-09", buffer[..written].ToString());
    }

    [Fact]
    public void TryFormat_year_only_to_span()
    {
        var yd = new YearDate(1999);
        Span<char> buffer = stackalloc char[10];
        Assert.True(yd.TryFormat(buffer, out var written, [], CultureInfo.InvariantCulture));
        Assert.Equal("1999", buffer[..written].ToString());
    }

    // These cultures use a calendar other than the Gregorian one by default.
    [Theory]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    public void Default_format_ignores_culture(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var original = CultureInfo.CurrentCulture;
        var value = new YearDate(2024, 3, 15);
        Span<char> buffer = stackalloc char[10];
        try
        {
            CultureInfo.CurrentCulture = culture;

            Assert.Equal("2024-03-15", value.ToString());
            Assert.Equal("2024-03-15", value.ToString(null, culture));
            Assert.Equal("2024-03-15", $"{value}");
            Assert.True(value.TryFormat(buffer, out var written, [], culture));
            Assert.Equal("2024-03-15", buffer[..written].ToString());
            Assert.Equal(value, YearDate.Parse(value.ToString(), culture));
            Assert.Equal("2024", new YearDate(2024).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Explicit_format_uses_culture()
    {
        var value = new YearDate(2024, 3, 15);
        Assert.Equal("2567-03-15", value.ToString("yyyy-MM-dd", CultureInfo.GetCultureInfo("th-TH")));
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

        AssertGeneralFormat(new(2026, 12, 29), "2026-12-29", culture);
        AssertGeneralFormat(new(2026), "2026", culture);
        AssertGeneralFormat(new(42), "0042", culture);
        AssertGeneralFormat(YearDate.Empty, "", culture);

        static void AssertGeneralFormat(YearDate value, string expected, CultureInfo culture)
        {
            Span<char> buffer = stackalloc char[expected.Length];

            Assert.Equal(expected, value.ToString("G", culture));
            Assert.Equal(expected, string.Create(culture, $"{value:G}"));
            Assert.Equal(expected, string.Format(culture, "{0:G}", value));

            Assert.True(value.TryFormat(buffer, out var written, "G", culture));
            Assert.Equal(expected.Length, written);
            Assert.Equal(expected, buffer.ToString());

            if (expected.Length > 0)
            {
                Assert.False(value.TryFormat(buffer[..^1], out written, "G", culture));
                Assert.Equal(0, written);
            }
        }
    }

    // The case of a letter can change the meaning of a date format, so g is not another way to write G.
    [Theory]
    [InlineData("g")]
    [InlineData("s")]
    [InlineData("t")]
    public void Unsupported_format_throws_for_a_full_date_only(string format)
    {
        var date = new YearDate(2026, 12, 29);

        _ = Assert.Throws<FormatException>(() => date.ToString(format, CultureInfo.InvariantCulture));
        _ = Assert.Throws<FormatException>(
            () => date.TryFormat(new char[40], out _, format, CultureInfo.InvariantCulture));

        Assert.Equal("2026", new YearDate(2026).ToString(format, CultureInfo.InvariantCulture));
        Assert.Equal("", YearDate.Empty.ToString(format, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("d", "12/29/2026")]
    [InlineData("D", "Tuesday, 29 December 2026")]
    [InlineData("o", "2026-12-29")]
    [InlineData("y", "2026 December")]
    [InlineData("yyyy", "2026")]
    [InlineData("%g", "A.D.")]
    [InlineData("GG", "GG")]
    public void Other_formats_apply_to_a_full_date(string format, string expected)
    {
        var date = new YearDate(2026, 12, 29);
        Span<char> buffer = stackalloc char[40];

        Assert.Equal(expected, date.ToString(format, CultureInfo.InvariantCulture));
        Assert.True(date.TryFormat(buffer, out var written, format, CultureInfo.InvariantCulture));
        Assert.Equal(expected, buffer[..written].ToString());
    }

    // ------------------------------------------------------------------
    //  Parsing
    // ------------------------------------------------------------------

    [Fact]
    public void Parse_iso_date_string()
    {
        var yd = YearDate.Parse("2024-03-15", CultureInfo.InvariantCulture);
        Assert.Equal(2024, yd.Year);
        Assert.Equal(3, yd.Month);
        Assert.Equal(15, yd.Day);
        Assert.True(yd.HasDayAndMonth);
    }

    [Fact]
    public void Parse_year_only_string()
    {
        var yd = YearDate.Parse("2024", CultureInfo.InvariantCulture);
        Assert.Equal(2024, yd.Year);
        Assert.True(yd.HasYearOnly);
    }

    [Fact]
    public void Parse_invalid_string_throws()
    {
        _ = Assert.Throws<FormatException>(() => YearDate.Parse("not-a-date", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Parse_null_throws()
    {
        _ = Assert.Throws<ArgumentNullException>(() => YearDate.Parse(null!, null));
    }

    [Fact]
    public void TryParse_empty_span_returns_empty()
    {
        Assert.True(YearDate.TryParse([], null, out var result));
        Assert.Equal(YearDate.Empty, result);
    }

    [Fact]
    public void TryParse_null_string_returns_false()
    {
        Assert.False(YearDate.TryParse(null, out var result));
        Assert.Equal(YearDate.Empty, result);
    }

    [Fact]
    public void TryParse_four_digit_non_numeric_returns_false()
    {
        Assert.False(YearDate.TryParse("abcd".AsSpan(), null, out _));
    }

    [Theory]
    [InlineData("0000")]
    [InlineData("-123")]
    [InlineData(" 999")]
    [InlineData("999 ")]
    [InlineData("+999")]
    public void TryParse_invalid_year_returns_false(string input)
    {
        Assert.False(YearDate.TryParse(input, out _));
        Assert.False(YearDate.TryParse(input.AsSpan(), null, out _));
    }

    [Fact]
    public void TryParse_valid_iso_date()
    {
        Assert.True(YearDate.TryParse("2000-12-31", out var result));
        Assert.Equal(2000, result.Year);
        Assert.Equal(12, result.Month);
        Assert.Equal(31, result.Day);
    }

    [Fact]
    public void TryParse_valid_year_only()
    {
        Assert.True(YearDate.TryParse("1990", out var result));
        Assert.Equal(1990, result.Year);
        Assert.True(result.HasYearOnly);
    }

    [Fact]
    public void TryParse_invalid_returns_false()
    {
        Assert.False(YearDate.TryParse("xyz", out _));
    }

    // ------------------------------------------------------------------
    //  Comparison
    // ------------------------------------------------------------------

    [Fact]
    public void CompareTo_earlier_date_is_less()
    {
        var earlier = new YearDate(2020, 1, 1);
        var later = new YearDate(2024, 1, 1);
        Assert.True(earlier.CompareTo(later) < 0);
    }

    [Fact]
    public void CompareTo_same_date_is_zero()
    {
        var a = new YearDate(2024, 6, 15);
        var b = new YearDate(2024, 6, 15);
        Assert.Equal(0, a.CompareTo(b));
    }

    [Fact]
    public void Operator_less_than()
    {
        var a = new YearDate(2020);
        var b = new YearDate(2024);
        Assert.True(a < b);
        Assert.False(b < a);
    }

    [Fact]
    public void Operator_greater_than()
    {
        var a = new YearDate(2024);
        var b = new YearDate(2020);
        Assert.True(a > b);
        Assert.False(b > a);
    }

    [Fact]
    public void Operator_less_than_or_equal()
    {
        var a = new YearDate(2020);
        var b = new YearDate(2024);
        var c = new YearDate(2020);
        Assert.True(a <= b);
        Assert.True(a <= c);
    }

    [Fact]
    public void Operator_greater_than_or_equal()
    {
        var a = new YearDate(2024);
        var b = new YearDate(2020);
        var c = new YearDate(2024);
        Assert.True(a >= b);
        Assert.True(a >= c);
    }

    // ------------------------------------------------------------------
    //  Equality (record struct)
    // ------------------------------------------------------------------

    [Fact]
    public void Equal_full_dates_are_equal()
    {
        var a = new YearDate(2024, 3, 15);
        var b = new YearDate(2024, 3, 15);
        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.False(a != b);
    }

    [Fact]
    public void Different_dates_are_not_equal()
    {
        var a = new YearDate(2024, 3, 15);
        var b = new YearDate(2024, 3, 16);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Year_only_and_full_date_differ_when_same_year()
    {
        var yearOnly = new YearDate(2024);
        var fullDate = new YearDate(2024, 1, 1);
        // They differ because _kind is part of the record
        Assert.NotEqual(yearOnly, fullDate);
        Assert.NotEqual(0, yearOnly.CompareTo(fullDate));
        Assert.Equal(-yearOnly.CompareTo(fullDate), fullDate.CompareTo(yearOnly));
    }

    [Theory]
    [InlineData("14:30")]
    [InlineData("14:30:00")]
    [InlineData("2:15 PM")]
    public void TryParse_time_only_string_returns_false(string input)
    {
        Assert.False(YearDate.TryParse(input, CultureInfo.InvariantCulture, out _));
        _ = Assert.Throws<FormatException>(() => YearDate.Parse(input, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("2020-05-17")]
    [InlineData("2020-05-17T00:00:00")]
    [InlineData("2020-05-17T00:00:00Z")]
    [InlineData("2020-05-17 00:00")]
    [InlineData("05/17/2020")]
    [InlineData("05.17.2020")]
    [InlineData("12:34:56.2020 05/17/2020")]
    public void TryParse_retains_invariant_date_and_timestamp_compatibility(string input)
    {
        Assert.True(YearDate.TryParse(input, CultureInfo.GetCultureInfo("en-GB"), out var result));
        Assert.Equal(new YearDate(2020, 5, 17), result);
    }

    [Theory]
    [InlineData("2020-05-17T01:00:00+05:00")] // 16 May in UTC
    [InlineData("2020-05-17T23:00:00-05:00")] // 18 May in UTC
    [InlineData("05/17/2020 01:00 +05:00")]
    public void TryParse_timestamp_with_offset_keeps_the_written_date(string input)
    {
        Assert.True(YearDate.TryParse(input, out var result));
        Assert.Equal(new YearDate(2020, 5, 17), result);
        Assert.Equal(new YearDate(2020, 5, 17), JsonSerializer.Deserialize<YearDate>($"\"{input}\""));
    }

    [Theory]
    [InlineData("12:34,2024-05-17", 5, 17)]
    [InlineData("12:34:56, 2024-05-17", 5, 17)]
    [InlineData("2024-01-29T23:59:59.999999999Z", 1, 29)]
    [InlineData("2024-01-29T23:59:59.9999999Z", 1, 29)]
    [InlineData("2024-01-01T23:59:59.99999999-05:00", 1, 1)]
    [InlineData("2024-02-29T23:59:59,99999999Z", 2, 29)]
    [InlineData("2024-12-31T23:59:59.99999999+05:00", 12, 31)]
    [InlineData("2024-05-17 11:59:59.999999999 PM", 5, 17)]
    [InlineData("2024-05-17T24:00", 5, 17)]
    [InlineData("2024-02-29T24:00:00Z", 2, 29)]
    [InlineData("2024-12-31 24 : 00 : 00", 12, 31)]
    [InlineData("05/01/2024 24:00:00", 5, 1)]
    [InlineData("2024-05-24T00:00:00Z", 5, 24)]
    [InlineData("2024-05-01T00:24:00Z", 5, 1)]
    [InlineData("2024-05-17T00:00:00.000000001Z", 5, 17)]
    [InlineData("2024-05-17T00:00:00.000000009999999Z", 5, 17)]
    public void Timestamp_preserves_the_date_in_text_and_json(string text, int month, int day)
    {
        var expected = new YearDate(2024, month, day);
        Assert.True(YearDate.TryParse(text, out var result));
        Assert.Equal(expected, result);
        Assert.Equal(expected, JsonSerializer.Deserialize<YearDate>(JsonSerializer.Serialize(text)));
    }

    // The framework would supply the current year for the first group and the first of the month for the last.
    [Theory]
    [InlineData("5/6")]
    [InlineData("6 May")]
    [InlineData("May 6")]
    [InlineData("May 6 14:30")]
    [InlineData("14:30 May 6")]
    [InlineData("05/06/24")]
    [InlineData("6 May 24")]
    [InlineData("24-05-06")]
    [InlineData("2024-02")]
    [InlineData("2024-01")]
    [InlineData("1/2024")]
    [InlineData("02/2024")]
    [InlineData("May 2024")]
    [InlineData("2024 May")]
    [InlineData("01:01:01 2024-01")]
    public void TryParse_date_without_four_digit_year_or_day_returns_false(string input)
    {
        Assert.False(YearDate.TryParse(input, out _));
    }

    [Theory]
    [InlineData("123\0")]
    [InlineData("2024-05-17\0")]
    [InlineData("2024-05-17T24:00:00\0")]
    [InlineData("2024-05-17T24:00:01")]
    [InlineData("2024-05 24:00")]
    [InlineData("05/17/24 12:34:56.2024")]
    [InlineData("05/17/24 12:34: 56.2024")]
    [InlineData("05/17/24 12 : 34 : 56,2024")]
    [InlineData("05/17/24 12:34:56.20242024")]
    [InlineData("2024-05 23:59:59.999999999")]
    public void Malformed_dates_are_rejected_in_text_and_json(string text)
    {
        Assert.False(YearDate.TryParse(text, out _));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<YearDate>(JsonSerializer.Serialize(text)));
    }

    [Theory]
    [InlineData("2024-05-01")]
    [InlineData("2024-5-1")]
    [InlineData("2024/05/01")]
    [InlineData("05/01/2024")]
    [InlineData("1 May 2024")]
    [InlineData("May 1, 2024")]
    [InlineData("2024 May 1")]
    [InlineData("01-May-2024")]
    [InlineData("2024-05-01T01:01:01Z")]
    [InlineData("2024-05-01 1:01 PM")]
    [InlineData("01:01 2024-05-01")]
    [InlineData("Wed, 01 May 2024 01:01:01 GMT")]
    [InlineData("Wednesday, 1 May 2024")]
    public void TryParse_first_day_of_month_succeeds(string input)
    {
        Assert.True(YearDate.TryParse(input, out var result));
        Assert.Equal(new YearDate(2024, 5, 1), result);
    }

    [Fact]
    public void TryParse_retains_invariant_ambiguous_date_interpretation()
    {
        Assert.True(YearDate.TryParse("05/06/2020", CultureInfo.GetCultureInfo("en-GB"), out var result));
        Assert.Equal(new YearDate(2020, 5, 6), result);
    }

    // ------------------------------------------------------------------
    //  DayOfWeek
    // ------------------------------------------------------------------

    [Fact]
    public void DayOfWeek_returns_correct_value()
    {
        // 2024-03-15 is a Friday
        var yd = new YearDate(2024, 3, 15);
        Assert.Equal(DayOfWeek.Friday, yd.DayOfWeek);
    }
}
