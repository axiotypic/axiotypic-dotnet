// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// Represents a full date or a year alone, as permitted by the OpenID Connect birthdate claim.
/// </summary>
/// <remarks>
/// <para>
/// Without a format, or with <c>G</c>, a value is written as <c>yyyy-MM-dd</c> or <c>yyyy</c> in the Gregorian
/// calendar, whatever the culture.
/// </para>
/// <para>
/// Parsing accepts an empty string, a four-digit year or a full date with an optional time and offset.
/// It uses the invariant culture and ignores the format provider. A full date must state the day and all four digits of
/// the year. A timestamp keeps its written date. For example, <c>2020-05-17T01:00:00+05:00</c> and
/// <c>2020-05-17T24:00</c> both give 17 May 2020.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonStringYearDateConverter))]
public readonly record struct YearDate : IComparable<YearDate>, ISpanParsable<YearDate>, ISpanFormattable
{
    private const byte KindEmpty = 0;
    private const byte KindYearOnly = 1;
    private const byte KindFullDate = 2;

    private const string FullDateFormat = "yyyy-MM-dd";

    private readonly DateOnly _date;
    private readonly byte _kind;

    /// <summary>
    /// The default empty <see cref="YearDate"/>.
    /// </summary>
    public static readonly YearDate Empty;

    /// <summary>
    /// Initializes a new value with a year value only.
    /// </summary>
    /// <param name="year">The year, from 1 through 9999.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="year"/> is outside the range 1 through 9999.</exception>
    public YearDate(int year)
    {
        _date = new(year, 1, 1);
        _kind = KindYearOnly;
    }

    /// <summary>
    /// Initializes a new value with a year, month and day.
    /// </summary>
    /// <param name="year">The year, from 1 through 9999.</param>
    /// <param name="month">The month, from 1 through 12.</param>
    /// <param name="day">A valid day in the given month and year.</param>
    /// <exception cref="ArgumentOutOfRangeException">The components do not form a valid <see cref="DateOnly"/>.</exception>
    public YearDate(int year, int month, int day)
    {
        _date = new(year, month, day);
        _kind = KindFullDate;
    }

    /// <summary>
    /// Initializes a new value with the year, month and day configured from the <see cref="DateOnly"/> value.
    /// </summary>
    public YearDate(DateOnly date)
    {
        _date = date;
        _kind = KindFullDate;
    }

    /// <summary>
    /// Initializes a new value with the year, month and day configured from the <see cref="DateTime"/> value.
    /// </summary>
    public YearDate(DateTime date)
    {
        _date = DateOnly.FromDateTime(date);
        _kind = KindFullDate;
    }

    /// <summary>
    /// Gets a value indicating whether the value is <see cref="Empty"/>.
    /// </summary>
    public bool IsEmpty => _kind == KindEmpty;

    /// <summary>
    /// Gets a value indicating whether the value carries a full date (day and month) in addition to the year.
    /// </summary>
    public bool HasDayAndMonth => _kind == KindFullDate;

    /// <summary>
    /// Gets a value indicating whether the value carries only a year (no day or month).
    /// </summary>
    public bool HasYearOnly => _kind == KindYearOnly;

    /// <summary>
    /// Gets the date, or <see langword="null"/> if the value has only a year or is <see cref="Empty"/>.
    /// </summary>
    /// <remarks>
    /// Use this property to join on a date or to calculate an age. Unlike <see cref="ToDateOnly"/>, it never supplies a
    /// month or day that the value does not have.
    /// </remarks>
    public DateOnly? FullDate => HasDayAndMonth ? _date : null;

    /// <summary>
    /// Gets the year component, or <c>0</c> if the value is <see cref="Empty"/>.
    /// </summary>
    public int Year => _kind == KindEmpty ? 0 : _date.Year;

    /// <summary>
    /// Gets the month component, or <see langword="null"/> if the value has only a year or is <see cref="Empty"/>.
    /// </summary>
    public int? Month => HasDayAndMonth ? _date.Month : null;

    /// <summary>
    /// Gets the day component, or <see langword="null"/> if the value has only a year or is <see cref="Empty"/>.
    /// </summary>
    public int? Day => HasDayAndMonth ? _date.Day : null;

    /// <summary>
    /// Gets the day number (days since 0001-01-01), or <see langword="null"/> if the value has only a year or is <see cref="Empty"/>.
    /// </summary>
    public int? DayNumber => HasDayAndMonth ? _date.DayNumber : null;

    /// <summary>
    /// Gets the day of the week, or <see langword="null"/> if the value has only a year or is <see cref="Empty"/>.
    /// </summary>
    public DayOfWeek? DayOfWeek => HasDayAndMonth ? _date.DayOfWeek : null;

    /// <summary>
    /// Gets the day of the year, or <see langword="null"/> if the value has only a year or is <see cref="Empty"/>.
    /// </summary>
    public int? DayOfYear => HasDayAndMonth ? _date.DayOfYear : null;

    /// <inheritdoc/>
    public int CompareTo(YearDate other)
    {
        if (_kind == KindEmpty)
        {
            return other._kind == KindEmpty ? 0 : -1;
        }

        if (other._kind == KindEmpty)
        {
            return 1;
        }

        var dateComparison = _date.CompareTo(other._date);
        return dateComparison != 0 ? dateComparison : _kind.CompareTo(other._kind);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <summary>
    /// Formats the value as <see cref="ToString(string?, IFormatProvider?)"/> does, using the current culture.
    /// </summary>
    /// <exception cref="FormatException">The value is a full date and the format is unsupported.</exception>
    public string ToString(string? format)
    {
        return ToString(format, null);
    }

    /// <summary>
    /// Returns a <see cref="DateOnly"/> for any value, with the first day of the year for a year alone and 0001-01-01
    /// for <see cref="Empty"/>.
    /// </summary>
    /// <remarks>
    /// The result does not show whether the value had a month and day. To get only a date that it had, use
    /// <see cref="FullDate"/>.
    /// </remarks>
    public DateOnly ToDateOnly()
    {
        return _date;
    }

    /// <summary>
    /// Returns a <see cref="DateTime"/> at midnight for any value, with the first day of the year for a year alone and
    /// 0001-01-01 for <see cref="Empty"/>.
    /// </summary>
    /// <remarks>
    /// The result does not show whether the value had a month and day. To get only a date that it had, use
    /// <see cref="FullDate"/>. The kind of the result is <see cref="DateTimeKind.Unspecified"/>.
    /// </remarks>
    public DateTime ToDateTime()
    {
        return _date.ToDateTime(TimeOnly.MinValue);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// For a full date, use an empty format or <c>G</c> for <c>yyyy-MM-dd</c> in the Gregorian calendar, whatever the
    /// provider. Any other format is passed with the provider to <see cref="DateOnly"/>. A lowercase <c>g</c> is
    /// unsupported. A year alone is written as <c>yyyy</c> and an empty value as an empty string, whatever the format.
    /// </remarks>
    /// <exception cref="FormatException">The value is a full date and the format is unsupported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        if (_kind == KindEmpty)
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[25]; // Longer culture-specific formats use the fallback below.
        return TryFormat(buffer, out var charsWritten, format, formatProvider)
            ? buffer[..charsWritten].ToString()
            : _kind == KindFullDate
                ? _date.ToString(format, formatProvider)
                : _date.Year.ToString("0000", formatProvider);
    }

    /// <summary>
    /// Tries to format the value into the provided buffer as <c>yyyy-MM-dd</c> or <c>yyyy</c>. An empty value writes
    /// nothing and fits in any buffer.
    /// </summary>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, null);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// For a full date, use an empty format or <c>G</c> for <c>yyyy-MM-dd</c> in the Gregorian calendar, whatever the
    /// provider. Any other format is passed with the provider to <see cref="DateOnly"/>. A lowercase <c>g</c> is
    /// unsupported. A year alone is written as <c>yyyy</c> and an empty value as an empty string, whatever the format.
    /// </remarks>
    /// <exception cref="FormatException">The value is a full date and the format is unsupported.</exception>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (_kind == KindEmpty)
        {
            charsWritten = 0;
            return true;
        }

        // The case of a letter can change the meaning of a date format, so g is not accepted as another way to write G.
        if (format is "" or "G")
        {
            format = FullDateFormat;
            provider = CultureInfo.InvariantCulture;
        }

        return _kind == KindFullDate
            ? _date.TryFormat(destination, out charsWritten, format, provider)
            : _date.Year.TryFormat(destination, out charsWritten, "0000", provider);
    }

    /// <inheritdoc cref="Parse(string, IFormatProvider?)"/>
    public static YearDate Parse(string s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static YearDate Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, IFormatProvider?)"/>
    public static YearDate Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static YearDate Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Invalid {nameof(YearDate)} value.");
        return default; // unreachable
    }

    /// <inheritdoc cref="TryParse(string?, IFormatProvider?, out YearDate)"/>
    public static bool TryParse([NotNullWhen(true)] string? s, out YearDate result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out YearDate result)
    {
        if (s is null)
        {
            result = Empty;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out YearDate)"/>
    public static bool TryParse(ReadOnlySpan<char> s, out YearDate result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out YearDate result)
    {
        switch (s.Length)
        {
            case 0:
                result = Empty;
                return true;
            case 4 when !s.ContainsAnyExceptInRange('0', '9')
                && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year > 0:
                result = new(year);
                return true;
            case 4:
                result = default;
                return false;
            default:
                break;
        }

        if (DateOnly.TryParseExact(s, FullDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            result = new(date);
            return true;
        }

        if (!s.Contains('\0') && DateText.TryParseInvariant(s, out date)
            && DateText.ContainsYear(s, date.Year)
            && (date.Day != 1 || DateText.ContainsFirstDay(s, date))
            && (!TimeOnly.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                || DateOnly.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
        {
            result = new(date);
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts before <paramref name="right"/>.
    /// </summary>
    public static bool operator <(YearDate left, YearDate right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts before or is equal to <paramref name="right"/>.
    /// </summary>
    public static bool operator <=(YearDate left, YearDate right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts after <paramref name="right"/>.
    /// </summary>
    public static bool operator >(YearDate left, YearDate right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts after or is equal to <paramref name="right"/>.
    /// </summary>
    public static bool operator >=(YearDate left, YearDate right)
    {
        return left.CompareTo(right) >= 0;
    }
}
