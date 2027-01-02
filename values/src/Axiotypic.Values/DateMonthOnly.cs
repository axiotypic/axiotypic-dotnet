// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// Represents a month of a year in the Gregorian calendar.
/// </summary>
/// <remarks>
/// <para>
/// A value created from a date keeps only the year and month. A conversion to a date gives the first day of the month.
/// That day is a placeholder and not part of the value.
/// </para>
/// <para>
/// Without a format, or with <c>G</c>, a value is written as <c>yyyy-MM</c> in the Gregorian calendar, whatever the
/// culture.
/// </para>
/// <para>
/// Parsing reads <c>yyyy-MM</c> as a Gregorian month. For other text it uses <see cref="DateOnly"/> with the supplied
/// format provider. The text must state all four digits of the year. If the parser accepts a timestamp, the month
/// stays as written, even at <c>24:00</c> or when the time rounds to midnight.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2225:Operator overloads have named alternates", Justification = "Not needed")]
[JsonConverter(typeof(JsonStringDateMonthOnlyConverter))]
[StructLayout(LayoutKind.Sequential)]
public readonly record struct DateMonthOnly : ISpanFormattable, ISpanParsable<DateMonthOnly>, IComparable<DateMonthOnly>
{
    private const string Format = "yyyy-MM";

    /// <summary>
    /// Gets the earliest possible date that can be created.
    /// </summary>
    public static readonly DateMonthOnly MinValue = new(DateOnly.MinValue);

    /// <summary>
    /// Gets the latest possible date that can be created.
    /// </summary>
    public static readonly DateMonthOnly MaxValue = new(DateOnly.MaxValue);

    /// <summary>
    /// Initializes a new <see cref="DateMonthOnly"/> from a year and month in the Gregorian calendar.
    /// </summary>
    /// <param name="year">The year, from 1 through 9999.</param>
    /// <param name="month">The month, from 1 through 12.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="year"/> is outside the range 1 through 9999, or <paramref name="month"/> is outside the range 1
    /// through 12.
    /// </exception>
    public DateMonthOnly(int year, int month)
    {
        // DateOnly checks both, but its exception does not name the argument that is wrong.
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9999);
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);

        StartOfMonth = new(year, month, 1);
    }

    /// <summary>
    /// Initializes a new <see cref="DateMonthOnly"/> from a <see cref="DateOnly"/>, retaining only the year and month.
    /// </summary>
    public DateMonthOnly(DateOnly date)
    {
        StartOfMonth = new(date.Year, date.Month, 1);
    }

    /// <summary>
    /// Gets the first day of the month represented by this value.
    /// </summary>
    public DateOnly StartOfMonth { get; }

    /// <summary>
    /// Gets the year component of the value.
    /// </summary>
    public int Year => StartOfMonth.Year;

    /// <summary>
    /// Gets the month component of the value.
    /// </summary>
    public int Month => StartOfMonth.Month;

    /// <summary>
    /// Gets a number that increases by one from each month to the next, calculated as <c>(Year * 12) + Month</c>.
    /// </summary>
    /// <remarks>
    /// Use it to order months or to find how far apart two of them are. It is not a count of months since the start of
    /// the calendar, because January of year 1 is 13. To count from zero, as <see cref="DateOnly.DayNumber"/> does for
    /// days, subtract <see cref="MinValue"/> and read <see cref="AgeInMonths.TotalMonths"/> of the result.
    /// </remarks>
    public int TotalMonths => (Year * 12) + StartOfMonth.Month;

    /// <summary>
    /// Gets the day of the week for the first day of the month.
    /// </summary>
    public DayOfWeek DayOfWeek => StartOfMonth.DayOfWeek;

    /// <summary>
    /// Returns a new value with the specified number of months added.
    /// </summary>
    public DateMonthOnly AddMonths(int months)
    {
        return new(StartOfMonth.AddMonths(months));
    }

    /// <summary>
    /// Returns a new value with the specified number of years added.
    /// </summary>
    public DateMonthOnly AddYears(int years)
    {
        return new(StartOfMonth.AddYears(years));
    }

    /// <inheritdoc/>
    public int CompareTo(DateMonthOnly other)
    {
        return StartOfMonth.CompareTo(other.StartOfMonth);
    }

    /// <summary>
    /// Deconstructs the value into its <paramref name="year"/> and <paramref name="month"/> components.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Deconstruct(out int year, out int month)
    {
        year = Year;
        month = Month;
    }

    /// <summary>
    /// Returns the first day of the month as a <see cref="DateOnly"/>.
    /// </summary>
    /// <remarks>
    /// The value records no day, so do not treat the first as an observed one. <see cref="StartOfMonth"/> gives the same
    /// date under a name that says so.
    /// </remarks>
    public DateOnly ToDateOnly()
    {
        return StartOfMonth;
    }

    /// <summary>
    /// Returns the first day of the month at midnight as a <see cref="DateTime"/>.
    /// </summary>
    /// <remarks>
    /// The value records no day or time, so do not treat either as observed. The kind of the result is
    /// <see cref="DateTimeKind.Unspecified"/>.
    /// </remarks>
    public DateTime ToDateTime()
    {
        return ToDateOnly().ToDateTime(TimeOnly.MinValue);
    }

    /// <summary>
    /// Creates a <see cref="DateMonthOnly"/> from a <see cref="DateOnly"/> by retaining only the year and month.
    /// </summary>
    public static DateMonthOnly FromDateOnly(DateOnly date)
    {
        return new(date);
    }

    /// <summary>
    /// Creates a <see cref="DateMonthOnly"/> from a <see cref="DateTime"/> by retaining only the year and month.
    /// </summary>
    public static DateMonthOnly FromDateTime(DateTime date)
    {
        return new(DateOnly.FromDateTime(date));
    }

    /// <summary>
    /// Creates a <see cref="DateMonthOnly"/> from a <see cref="DateTimeOffset"/> by retaining only the year and month.
    /// </summary>
    public static DateMonthOnly FromDateTimeOffset(DateTimeOffset date)
    {
        return new(new(date.Year, date.Month, 1));
    }

    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, IFormatProvider?)"/>
    public static DateMonthOnly Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static DateMonthOnly Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Invalid {nameof(DateMonthOnly)} value.");
        return default; // unreachable
    }

    /// <inheritdoc cref="Parse(string, IFormatProvider?)"/>
    public static DateMonthOnly Parse(string s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static DateMonthOnly Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out DateMonthOnly)"/>
    public static bool TryParse(ReadOnlySpan<char> s, out DateMonthOnly result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out DateMonthOnly result)
    {
        if (DateOnly.TryParseExact(s, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || (!s.Contains('\0') && TryParseDate(s, provider, out date)))
        {
            result = new(date);
            return true;
        }

        result = default;
        return false;
    }

    /// <inheritdoc cref="TryParse(string?, IFormatProvider?, out DateMonthOnly)"/>
    public static bool TryParse([NotNullWhen(true)] string? s, out DateMonthOnly result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out DateMonthOnly result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    private static bool TryParseDate(ReadOnlySpan<char> s, IFormatProvider? provider, out DateOnly date)
    {
        if (!DateOnly.TryParse(s, provider, out date))
        {
            return false;
        }

        // DateOnly accepts some ISO timestamps but discards the time. Only a rollover to the
        // first day can change the month, so check the clock in that case.
        if (date.Day == 1 && s.Contains(':') && DateText.TryParseInvariant(s, out var written)
            && written.DayNumber + 1 == date.DayNumber)
        {
            date = written;
        }

        // The framework reads ISO timestamps as Gregorian even outside the provider's calendar.
        if (DateText.ContainsYear(s, date.Year))
        {
            return true;
        }

        var calendar = DateTimeFormatInfo.GetInstance(provider).Calendar;
        var midnight = date.ToDateTime(TimeOnly.MinValue);
        return midnight >= calendar.MinSupportedDateTime && midnight <= calendar.MaxSupportedDateTime
            && DateText.ContainsYear(s, calendar.GetYear(midnight));
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(Format, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Formats the value as <see cref="ToString(string?, IFormatProvider?)"/> does, using the current culture.
    /// </summary>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public string ToString(string? format)
    {
        return ToString(format, null);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Use an empty format or <c>G</c> for <c>yyyy-MM</c> in the Gregorian calendar, whatever the provider. Any other
    /// format is passed with the provider to <see cref="DateOnly"/>, which formats the first day of the month. A
    /// lowercase <c>g</c> is unsupported.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        if (format is null or "" or "G")
        {
            format = Format;
            formatProvider = CultureInfo.InvariantCulture;
        }

        return StartOfMonth.ToString(format, formatProvider);
    }

    /// <summary>
    /// Tries to format the value into the provided buffer using the default <c>yyyy-MM</c> format.
    /// </summary>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, Format, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Use an empty format or <c>G</c> for <c>yyyy-MM</c> in the Gregorian calendar, whatever the provider. Any other
    /// format is passed with the provider to <see cref="DateOnly"/>, which formats the first day of the month. A
    /// lowercase <c>g</c> is unsupported.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        // The case of a letter can change the meaning of a date format, so g is not accepted as another way to write G.
        if (format is "" or "G")
        {
            format = Format;
            provider = CultureInfo.InvariantCulture;
        }

        return StartOfMonth.TryFormat(destination, out charsWritten, format, provider);
    }

    /// <summary>
    /// Converts a <see cref="DateMonthOnly"/> to a <see cref="DateOnly"/> representing the first day of the month.
    /// </summary>
    public static explicit operator DateOnly(DateMonthOnly dateMonthOnly)
    {
        return dateMonthOnly.StartOfMonth;
    }

    /// <summary>
    /// Converts a <see cref="DateOnly"/> to a <see cref="DateMonthOnly"/>, discarding the day component.
    /// </summary>
    public static explicit operator DateMonthOnly(DateOnly date)
    {
        return new(date);
    }

    /// <summary>
    /// Returns the difference between two <see cref="DateMonthOnly"/> values as an <see cref="AgeInMonths"/>.
    /// </summary>
    public static AgeInMonths operator -(DateMonthOnly a, DateMonthOnly b)
    {
        return new(a.Year - b.Year, a.Month - b.Month);
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> is earlier than <paramref name="right"/>.
    /// </summary>
    public static bool operator <(DateMonthOnly left, DateMonthOnly right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> is earlier than or equal to <paramref name="right"/>.
    /// </summary>
    public static bool operator <=(DateMonthOnly left, DateMonthOnly right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> is later than <paramref name="right"/>.
    /// </summary>
    public static bool operator >(DateMonthOnly left, DateMonthOnly right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> is later than or equal to <paramref name="right"/>.
    /// </summary>
    public static bool operator >=(DateMonthOnly left, DateMonthOnly right)
    {
        return left.CompareTo(right) >= 0;
    }
}
