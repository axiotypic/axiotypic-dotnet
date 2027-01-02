// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values.Units;

/// <summary>
/// Represents a length quantity, stored internally in millimeters.
/// </summary>
/// <remarks>
/// Conversion uses <see cref="double"/>, so a value in another unit can change in its last digit: 1.001 m and 1001 mm
/// are not equal. Use <see cref="DecimalQuantity"/> where decimal precision matters.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonStringLengthConverter))]
public readonly record struct Length
    : IQuantity<double, UnitOfLength>,
      IComparable<Length>,
      ISpanFormattable,
      ISpanParsable<Length>,
      IRepeatableHash64
{
    private Length(double valueInMillimeters)
    {
        Amount = valueInMillimeters == 0d ? 0d : valueInMillimeters;
    }

    /// <summary>
    /// Gets the amount of the quantity.
    /// </summary>
    public double Amount { get; }

    /// <summary>
    /// Gets the units of the amount of the quantity.
    /// </summary>
    public UnitOfLength Units => UnitOfLength.Millimeter;

    /// <summary>
    /// Returns the amount of this length in the given <paramref name="unit"/>. The result is a number, not a
    /// <see cref="Length"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unit"/> is <see langword="null"/>.</exception>
    public double GetValueIn(UnitOfLength unit)
    {
        ArgumentNullException.ThrowIfNull(unit);

        return unit == UnitOfLength.Millimeter ? Amount : Amount / unit.BaseUnits;
    }

    /// <summary>
    /// Returns the length expressed in the given <paramref name="unitOfLength"/>, as <see cref="GetValueIn"/> does.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfLength"/> is <see langword="null"/>.</exception>
    public double ConvertValueTo(UnitOfLength unitOfLength)
    {
        ArgumentNullException.ThrowIfNull(unitOfLength);

        return GetValueIn(unitOfLength);
    }

    /// <summary>
    /// Gets the length in millimeters.
    /// </summary>
    public double Millimeters => Amount;

    /// <summary>
    /// Gets the length in centimeters.
    /// </summary>
    public double Centimeters => GetValueIn(UnitOfLength.Centimeter);

    /// <summary>
    /// Gets the length in meters.
    /// </summary>
    public double Meters => GetValueIn(UnitOfLength.Meter);

    /// <summary>
    /// Gets the length in kilometers.
    /// </summary>
    public double Kilometers => GetValueIn(UnitOfLength.Kilometer);

    /// <summary>
    /// A <see cref="Length"/> of zero millimeters.
    /// </summary>
    public static readonly Length Zero;

    /// <summary>
    /// Creates a <see cref="Length"/> from a value in millimeters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite.</exception>
    public static Length FromMillimeters(double mm)
    {
        return new Length(QuantityAmount.ToBaseUnits(mm, 1));
    }

    /// <summary>
    /// Creates a <see cref="Length"/> from a value in centimeters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in millimeters.</exception>
    public static Length FromCentimeters(double cm)
    {
        return new Length(QuantityAmount.ToBaseUnits(cm, UnitOfLength.Centimeter.BaseUnits));
    }

    /// <summary>
    /// Creates a <see cref="Length"/> from a value in meters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in millimeters.</exception>
    public static Length FromMeters(double m)
    {
        return new Length(QuantityAmount.ToBaseUnits(m, UnitOfLength.Meter.BaseUnits));
    }

    /// <summary>
    /// Creates a <see cref="Length"/> from a value in kilometers.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in millimeters.</exception>
    public static Length FromKilometers(double km)
    {
        return new Length(QuantityAmount.ToBaseUnits(km, UnitOfLength.Kilometer.BaseUnits));
    }

    /// <summary>
    /// Creates a <see cref="Length"/> from an amount in the given <paramref name="unit"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unit"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in millimeters.</exception>
    public static Length From(double amount, UnitOfLength unit)
    {
        ArgumentNullException.ThrowIfNull(unit);

        return new Length(QuantityAmount.ToBaseUnits(amount, unit.BaseUnits));
    }

    /// <summary>
    /// Parses text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "5 cm")
    /// into a <see cref="Length"/>, using the current culture.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a length, or the length is too large.</exception>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Length)" path="/remarks"/>
    public static Length Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "5 cm")
    /// into a <see cref="Length"/>, using <paramref name="provider"/>, or else the current culture, for the amount.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a length, or the length is too large.</exception>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Length)" path="/remarks"/>
    public static Length Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);

        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Parses text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "5 cm")
    /// into a <see cref="Length"/>, using the current culture.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="s"/> is not a length, or the length is too large.</exception>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Length)" path="/remarks"/>
    public static Length Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "5 cm")
    /// into a <see cref="Length"/>, using <paramref name="provider"/>, or else the current culture, for the amount.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="s"/> is not a length, or the length is too large.</exception>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Length)" path="/remarks"/>
    public static Length Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TryParse(s, provider, out var result)
            ? result
            : throw new FormatException("Invalid length value.");
    }

    /// <summary>
    /// Attempts to parse text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "5 cm")
    /// into a <see cref="Length"/>, using the current culture.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Length)" path="/remarks"/>
    public static bool TryParse([NotNullWhen(true)] string? s, out Length result)
    {
        return TryParse(s, null, out result);
    }

    /// <summary>
    /// Attempts to parse text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "5 cm")
    /// into a <see cref="Length"/>, using <paramref name="provider"/>, or else the current culture, for the amount.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Length)" path="/remarks"/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Length result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Attempts to parse text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "5 cm")
    /// into a <see cref="Length"/>, using the current culture.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Length)" path="/remarks"/>
    public static bool TryParse(ReadOnlySpan<char> s, out Length result)
    {
        return TryParse(s, null, out result);
    }

    /// <summary>
    /// Attempts to parse text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "5 cm")
    /// into a <see cref="Length"/>, using <paramref name="provider"/>, or else the current culture, for the amount.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Digits can be grouped only where the culture groups them. In en-US, "1,250.5 m" is read, and "2,5 m" is refused
    /// because it probably has a decimal comma. "2,500 m" is read as 2500, even if the writer meant 2.5, so give the
    /// culture of the person who wrote the text.
    /// </remarks>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Length result)
    {
        return TryParse(s, QuantityText.DisplayStyle, provider, out result);
    }

    internal static bool TryParse(
        ReadOnlySpan<char> s,
        NumberStyles style,
        IFormatProvider? provider,
        out Length result)
    {
        if (QuantityText.TryParse(s, style, provider, out var amount, out var unit)
            && UnitOfLength.TryParse(unit, out var unitOfLength))
        {
            var millimeters = amount * unitOfLength.BaseUnits;

            if (double.IsFinite(millimeters))
            {
                result = new Length(millimeters);
                return true;
            }
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Returns a string of the form "&lt;amount&gt; mm" using the value in millimeters.
    /// </summary>
    public override string ToString()
    {
        return ToString(null, null, UnitOfLength.Millimeter);
    }

    /// <summary>
    /// Formats the length in millimeters using the given number format and the current culture.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="format"/> is not a valid number format.</exception>
    public string ToString(string? format)
    {
        return ToString(format, null);
    }

    /// <summary>
    /// Formats the length in millimeters using the default number format and the given format provider.
    /// </summary>
    public string ToString(IFormatProvider? provider)
    {
        return ToString(null, provider);
    }

    /// <summary>
    /// Formats the length in millimeters using the given format and format provider.
    /// </summary>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return ToString(format, formatProvider, UnitOfLength.Millimeter);
    }

    /// <summary>
    /// Formats the length in the given <paramref name="unitOfLength"/> using the supplied
    /// format and format provider, appending the unit's abbreviation.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfLength"/> is <see langword="null"/>.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider, UnitOfLength unitOfLength)
    {
        ArgumentNullException.ThrowIfNull(unitOfLength);

        return GetValueIn(unitOfLength).ToString(format, formatProvider) + " " + unitOfLength.Abbreviation;
    }

    /// <summary>
    /// Tries to write the text that <see cref="ToString()"/> returns into <paramref name="destination"/>.
    /// </summary>
    /// <returns><see langword="true"/> if the text fits; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, null);
    }

    /// <summary>
    /// Tries to write the text that <see cref="ToString(string?, IFormatProvider?)"/> returns into
    /// <paramref name="destination"/>.
    /// </summary>
    /// <returns><see langword="true"/> if the text fits; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not a valid number format.</exception>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        return QuantityText.TryFormat(
            Amount, " ", UnitOfLength.Millimeter.Abbreviation, destination, out charsWritten, format, provider);
    }

    /// <inheritdoc/>
    public int CompareTo(Length other)
    {
        return Amount.CompareTo(other.Amount);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var h0 = RepeatableHash64Provider.Default.GetRepeatableHashCode(Amount);
        var h1 = Units.GetRepeatableHashCode();
        return RepeatableHash64Provider.Default.CombineHashCodes(h0, h1);
    }

    /// <summary>Indicates whether <paramref name="left"/> is less than <paramref name="right"/>.</summary>
    public static bool operator <(Length left, Length right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is less than or equal to <paramref name="right"/>.</summary>
    public static bool operator <=(Length left, Length right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is greater than <paramref name="right"/>.</summary>
    public static bool operator >(Length left, Length right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is greater than or equal to <paramref name="right"/>.</summary>
    public static bool operator >=(Length left, Length right)
    {
        return left.CompareTo(right) >= 0;
    }
}
