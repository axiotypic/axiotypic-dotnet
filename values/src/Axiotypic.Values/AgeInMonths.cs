// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// Represents an age expressed as a total number of whole months.
/// </summary>
/// <remarks>
/// The text form is <c>years:months</c>. Parsing adds the two parts, which can each have a sign, so <c>1:15</c> is two
/// years and three months.
/// </remarks>
[JsonConverter(typeof(JsonStringAgeInMonthsConverter))]
[StructLayout(LayoutKind.Sequential)]
public readonly record struct AgeInMonths : ISpanFormattable, ISpanParsable<AgeInMonths>, IComparable<AgeInMonths>
{
    private const string DefaultFormat = "0";

    /// <summary>
    /// An <see cref="AgeInMonths"/> value of zero months.
    /// </summary>
    public static readonly AgeInMonths Zero;

    /// <summary>
    /// Initializes a new <see cref="AgeInMonths"/> from a number of years and additional months.
    /// </summary>
    /// <exception cref="OverflowException">The total number of months is outside the range of <see cref="int"/>.</exception>
    public AgeInMonths(int years, int months) : this(checked((int)((years * 12L) + months)))
    {
    }

    /// <summary>
    /// Initializes a new <see cref="AgeInMonths"/> from a total number of months.
    /// </summary>
    public AgeInMonths(int totalMonths)
    {
        TotalMonths = totalMonths;
    }

    /// <summary>
    /// The number of complete years represented by the value.
    /// </summary>
    public int Years => TotalMonths / 12;

    /// <summary>
    /// The number of months represented by the value in addition to the <see cref="Years"/>.
    /// </summary>
    public int Months => TotalMonths % 12;

    /// <summary>
    /// The total number of months represented by the value. This is the combined value of
    /// <see cref="Years"/> and <see cref="Months"/>.
    /// </summary>
    public int TotalMonths { get; }

    /// <summary>
    /// Returns a new value with the specified number of months added.
    /// </summary>
    /// <exception cref="OverflowException">The resulting total is outside the range of <see cref="int"/>.</exception>
    public AgeInMonths AddMonths(int months)
    {
        return new(checked(TotalMonths + months));
    }

    /// <summary>
    /// Returns a new value with the specified number of years (12 months each) added.
    /// </summary>
    /// <exception cref="OverflowException">The resulting total is outside the range of <see cref="int"/>.</exception>
    public AgeInMonths AddYears(int years)
    {
        return new(years, TotalMonths);
    }

    /// <inheritdoc/>
    public int CompareTo(AgeInMonths other)
    {
        return TotalMonths.CompareTo(other.TotalMonths);
    }

    /// <summary>
    /// Tries to format the value into the provided buffer using the default format.
    /// </summary>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, default);
    }

    /// <summary>
    /// Tries to format the value into the provided buffer using the specified format provider.
    /// </summary>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        IFormatProvider? provider)
    {
        return TryFormat(destination, out charsWritten, default, provider);
    }

    /// <summary>
    /// Tries to format the value into the provided buffer as <c>years:months</c>, whatever the format. The provider
    /// supplies only the negative sign.
    /// </summary>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (destination.Length >= 3 && Years.TryFormat(destination, out var charsWrittenYears, DefaultFormat, provider))
        {
            charsWritten = charsWrittenYears;

            if (destination.Length > charsWrittenYears)
            {
                destination[charsWrittenYears] = ':';
                charsWritten++;
                if (Months.TryFormat(destination[charsWritten..], out var charsWrittenMonths, DefaultFormat, provider))
                {
                    charsWritten += charsWrittenMonths;
                    return true;
                }
            }
        }

        charsWritten = 0;
        return false;
    }

    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, IFormatProvider?)"/>
    public static AgeInMonths Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, default);
    }

    /// <inheritdoc/>
    public static AgeInMonths Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Invalid {nameof(AgeInMonths)} value.");
        return default;
    }

    /// <inheritdoc cref="Parse(string, IFormatProvider?)"/>
    public static AgeInMonths Parse(string s)
    {
        return Parse(s, default);
    }

    /// <inheritdoc/>
    public static AgeInMonths Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out AgeInMonths)"/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        out AgeInMonths result)
    {
        return TryParse(s, default, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out AgeInMonths result)
    {
        // Integer parsing otherwise ignores trailing nulls in either component.
        if (s.Length < 3 || s.Contains('\0'))
        {
            result = default;
            return false;
        }

        var colonIndex = s.IndexOf(':');

        if (colonIndex < 0)
        {
            result = default;
            return false;
        }

        if (int.TryParse(s[..colonIndex], NumberStyles.Integer, provider, out var years) &&
            int.TryParse(s[(colonIndex + 1)..], NumberStyles.Integer, provider, out var months))
        {
            var totalMonths = (years * 12L) + months;
            if (totalMonths is >= int.MinValue and <= int.MaxValue)
            {
                result = new((int)totalMonths);
                return true;
            }
        }

        result = default;
        return false;
    }

    /// <inheritdoc cref="TryParse(string?, IFormatProvider?, out AgeInMonths)"/>
    public static bool TryParse([NotNullWhen(true)] string? s, out AgeInMonths result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out AgeInMonths result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(default, default);
    }

    /// <summary>
    /// Formats the value as <c>years:months</c>. The provider supplies only the negative sign.
    /// </summary>
    public string ToString(IFormatProvider? provider)
    {
        return ToString(null, provider);
    }

    /// <summary>
    /// Formats the value as <c>years:months</c>, whatever the format. The provider supplies only the negative sign.
    /// </summary>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        Span<char> destination = stackalloc char[16];
        return TryFormat(destination, out var charsWritten, format, formatProvider)
            ? new(destination[..charsWritten])
            : Years.ToString(DefaultFormat, formatProvider) + ":" + Months.ToString(DefaultFormat, formatProvider);
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> is less than <paramref name="right"/>.
    /// </summary>
    public static bool operator <(AgeInMonths left, AgeInMonths right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> is less than or equal to <paramref name="right"/>.
    /// </summary>
    public static bool operator <=(AgeInMonths left, AgeInMonths right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> is greater than <paramref name="right"/>.
    /// </summary>
    public static bool operator >(AgeInMonths left, AgeInMonths right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> is greater than or equal to <paramref name="right"/>.
    /// </summary>
    public static bool operator >=(AgeInMonths left, AgeInMonths right)
    {
        return left.CompareTo(right) >= 0;
    }
}
