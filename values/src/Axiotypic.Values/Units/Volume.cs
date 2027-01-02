// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values.Units;

/// <summary>
/// Represents a volume quantity, stored as an <see cref="Amount"/> together with the
/// <see cref="UnitOfVolume"/> in which the amount is expressed.
/// </summary>
/// <remarks>
/// Conversion uses <see cref="double"/>, so a value in another unit can change in its last digit. Equality compares
/// amounts in microliters, so 1.001 L and 1001 mL are not equal. The default value has no units and is distinct
/// from a volume of zero.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonStringVolumeConverter))]
public readonly record struct Volume
    : IQuantity<double, UnitOfVolume>,
      IComparable<Volume>,
      ISpanFormattable,
      ISpanParsable<Volume>,
      IRepeatableHash64
{
    private Volume(double amount, UnitOfVolume measure)
    {
        ArgumentNullException.ThrowIfNull(measure);

        _ = QuantityAmount.ToBaseUnits(amount, measure.BaseUnits);

        Amount = amount == 0d ? 0d : amount;
        Units = measure;
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount and <paramref name="unit"/>, which can be a custom one.
    /// </summary>
    /// <remarks>
    /// Parsing recognizes only the built-in units. It refuses the text of a volume in a custom unit, unless the unit
    /// shares an abbreviation with a built-in one. Then parsing succeeds but reads the built-in unit, which can give a
    /// different volume. JSON stores a volume in a custom unit in microliters, which gives an equal volume when it is
    /// read.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="unit"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume From(double amount, UnitOfVolume unit)
    {
        ArgumentNullException.ThrowIfNull(unit);

        return new Volume(amount, unit);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in cubic meters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume FromCubicMeters(double amount)
    {
        return new Volume(amount, UnitOfVolume.CubicMeter);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in cubic centimeters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume FromCubicCentimeters(double amount)
    {
        return new Volume(amount, UnitOfVolume.CubicCentimeter);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in cubic millimeters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume FromCubicMillimeters(double amount)
    {
        return new Volume(amount, UnitOfVolume.CubicMillimeter);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in liters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume FromLiters(double amount)
    {
        return new Volume(amount, UnitOfVolume.Liter);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in milliliters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume FromMilliliters(double amount)
    {
        return new Volume(amount, UnitOfVolume.Milliliter);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in microliters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume FromMicroliters(double amount)
    {
        return new Volume(amount, UnitOfVolume.Microliter);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in cubic meters, as
    /// <see cref="FromCubicMeters"/> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume CubicMeter(double amount)
    {
        return FromCubicMeters(amount);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in cubic centimeters, as
    /// <see cref="FromCubicCentimeters"/> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume CubicCentimeter(double amount)
    {
        return FromCubicCentimeters(amount);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in liters, as
    /// <see cref="FromLiters"/> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume Liter(double amount)
    {
        return FromLiters(amount);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in milliliters, as
    /// <see cref="FromMilliliters"/> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in microliters.</exception>
    public static Volume Milliliter(double amount)
    {
        return FromMilliliters(amount);
    }

    /// <summary>
    /// Parses text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "2.5 L")
    /// into a <see cref="Volume"/> in that unit, using the current culture.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a volume, or the volume is too large.</exception>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Volume)" path="/remarks"/>
    public static Volume Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "2.5 L")
    /// into a <see cref="Volume"/> in that unit, using <paramref name="provider"/>, or else the current culture, for the
    /// amount.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a volume, or the volume is too large.</exception>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Volume)" path="/remarks"/>
    public static Volume Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);

        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Parses text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "2.5 L")
    /// into a <see cref="Volume"/> in that unit, using the current culture.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="s"/> is not a volume, or the volume is too large.</exception>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Volume)" path="/remarks"/>
    public static Volume Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "2.5 L")
    /// into a <see cref="Volume"/> in that unit, using <paramref name="provider"/>, or else the current culture, for the
    /// amount.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="s"/> is not a volume, or the volume is too large.</exception>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Volume)" path="/remarks"/>
    public static Volume Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TryParse(s, provider, out var result)
            ? result
            : throw new FormatException("Invalid volume value.");
    }

    /// <summary>
    /// Attempts to parse text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "2.5 L")
    /// into a <see cref="Volume"/> in that unit, using the current culture.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Volume)" path="/remarks"/>
    public static bool TryParse([NotNullWhen(true)] string? s, out Volume result)
    {
        return TryParse(s, null, out result);
    }

    /// <summary>
    /// Attempts to parse text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "2.5 L")
    /// into a <see cref="Volume"/> in that unit, using <paramref name="provider"/>, or else the current culture, for the
    /// amount.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Volume)" path="/remarks"/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Volume result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Attempts to parse text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "2.5 L")
    /// into a <see cref="Volume"/> in that unit, using the current culture.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out Volume)" path="/remarks"/>
    public static bool TryParse(ReadOnlySpan<char> s, out Volume result)
    {
        return TryParse(s, null, out result);
    }

    /// <summary>
    /// Attempts to parse text of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" (for example, "2.5 L")
    /// into a <see cref="Volume"/> in that unit, using <paramref name="provider"/>, or else the current culture, for the
    /// amount.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Digits can be grouped only where the culture groups them. In en-US, "1,250.5 L" is read, and "2,5 L" is refused
    /// because it probably has a decimal comma. "2,500 L" is read as 2500, even if the writer meant 2.5, so give the
    /// culture of the person who wrote the text.
    /// </remarks>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Volume result)
    {
        return TryParse(s, QuantityText.DisplayStyle, provider, out result);
    }

    internal static bool TryParse(
        ReadOnlySpan<char> s,
        NumberStyles style,
        IFormatProvider? provider,
        out Volume result)
    {
        if (QuantityText.TryParse(s, style, provider, out var amount, out var unit)
            && UnitOfVolume.TryParse(unit, out var unitOfVolume)
            && double.IsFinite(amount * unitOfVolume.BaseUnits))
        {
            result = new Volume(amount, unitOfVolume);
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Gets the amount of the quantity in <see cref="Units"/>.
    /// </summary>
    public double Amount { get; }

    /// <summary>
    /// Gets the units in which <see cref="Amount"/> is expressed, or <see langword="null"/> for the default value.
    /// </summary>
    /// <remarks>
    /// The elements of a new array and an empty JSON string are default values too. Check for null before you use the
    /// units, for example with <c>if (volume.Units is { } units)</c>.
    /// </remarks>
    public UnitOfVolume? Units { get; }

    /// <summary>
    /// Returns the amount of this volume in the given <paramref name="unit"/>. The result is a number, not a
    /// <see cref="Volume"/>. It is infinite if it exceeds the range of a <see cref="double"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unit"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This <see cref="Volume"/> is the default value and has no units.</exception>
    public double GetValueIn(UnitOfVolume unit)
    {
        ArgumentNullException.ThrowIfNull(unit);

        var units = GetRequiredUnits();

        // Milliliters and cubic centimeters have the same scale. Going through microliters can round the amount.
        if (unit.BaseUnits == units.BaseUnits)
        {
            return Amount;
        }

        var baseAmount = GetBaseAmount(units);

        // A tiny amount loses digits, or becomes zero, when it is rounded to microliters. A unit smaller than a microliter
        // can bring it back into range. The built-in units are all larger.
        return unit.BaseUnits < 1 && Amount != 0 && !double.IsNormal(baseAmount)
            ? Rescale(Amount, units.BaseUnits, unit.BaseUnits)
            : baseAmount / unit.BaseUnits;
    }

    // Computes amount * from / to on numbers from 1 to 2, and applies the powers of two in one step at the end.
    private static double Rescale(double amount, double from, double to)
    {
        var amountExponent = Math.ILogB(amount);
        var fromExponent = Math.ILogB(from);
        var toExponent = Math.ILogB(to);

        var scaled = Math.ScaleB(amount, -amountExponent) * Math.ScaleB(from, -fromExponent)
            / Math.ScaleB(to, -toExponent);

        return Math.ScaleB(scaled, amountExponent + fromExponent - toExponent);
    }

    /// <summary>
    /// Returns the volume expressed in the given <paramref name="unitOfVolume"/>, as <see cref="GetValueIn"/> does.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfVolume"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This <see cref="Volume"/> is the default value and has no units.</exception>
    public double ConvertValueTo(UnitOfVolume unitOfVolume)
    {
        ArgumentNullException.ThrowIfNull(unitOfVolume);

        return GetValueIn(unitOfVolume);
    }

    /// <inheritdoc/>
    public bool Equals(Volume other)
    {
        if (Units is not { } units || other.Units is not { } otherUnits)
        {
            return Units is null && other.Units is null;
        }

        return GetBaseAmount(units) == other.GetBaseAmount(otherUnits);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return Units is { } units ? HashCode.Combine(GetBaseAmount(units), UnitOfVolume.Microliter) : 0;
    }

    /// <summary>
    /// Compares this volume to <paramref name="other"/> by converting both amounts to
    /// the common base unit before comparing.
    /// </summary>
    public int CompareTo(Volume other)
    {
        if (Units is not { } units)
        {
            return other.Units is null ? 0 : -1;
        }

        if (other.Units is not { } otherUnits)
        {
            return 1;
        }

        return GetBaseAmount(units).CompareTo(other.GetBaseAmount(otherUnits));
    }

    /// <summary>
    /// Returns a string of the form "&lt;amount&gt; &lt;unit-abbreviation&gt;" using
    /// <see cref="Amount"/> and <see cref="Units"/>, or an empty string if this is the default value.
    /// </summary>
    public override string ToString()
    {
        return Units is { } units ? ToString(null, null, units) : string.Empty;
    }

    /// <summary>
    /// Formats the volume in its current <see cref="Units"/> using the given number format and the current culture, or
    /// returns an empty string if this is the default value.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="format"/> is not a valid number format.</exception>
    public string ToString(string? format)
    {
        return ToString(format, null);
    }

    /// <summary>
    /// Formats the volume in its current <see cref="Units"/> using the default number format and the given format
    /// provider, or returns an empty string if this is the default value.
    /// </summary>
    public string ToString(IFormatProvider? provider)
    {
        return ToString(null, provider);
    }

    /// <summary>
    /// Formats the volume in its current <see cref="Units"/> using the given format and format provider,
    /// or returns an empty string if this is the default value.
    /// </summary>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return Units is { } units ? ToString(format, formatProvider, units) : string.Empty;
    }

    /// <summary>
    /// Formats the volume in the given <paramref name="unitOfVolume"/> using the supplied
    /// format and format provider, appending the unit's abbreviation.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfVolume"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This <see cref="Volume"/> is the default value and has no units.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider, UnitOfVolume unitOfVolume)
    {
        ArgumentNullException.ThrowIfNull(unitOfVolume);
        return GetValueIn(unitOfVolume).ToString(format, formatProvider) + " " + unitOfVolume.Abbreviation;
    }

    /// <summary>
    /// Tries to write the text that <see cref="ToString()"/> returns into <paramref name="destination"/>. The
    /// default value writes nothing and fits in any span.
    /// </summary>
    /// <returns><see langword="true"/> if the text fits; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, null);
    }

    /// <summary>
    /// Tries to write the text that <see cref="ToString(string?, IFormatProvider?)"/> returns into
    /// <paramref name="destination"/>. The default value writes nothing and fits in any span.
    /// </summary>
    /// <returns><see langword="true"/> if the text fits; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not a valid number format.</exception>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (Units is { } units)
        {
            return QuantityText.TryFormat(
                Amount, " ", units.Abbreviation, destination, out charsWritten, format, provider);
        }

        charsWritten = 0;
        return true;
    }

    // The caller has checked that this volume has units.
    private double GetBaseAmount(UnitOfVolume units)
    {
        var amount = Amount * units.BaseUnits;

        // A small negative amount in a custom unit can round to negative zero, which has a different repeatable hash.
        return amount == 0d ? 0d : amount;
    }

    private UnitOfVolume GetRequiredUnits()
    {
        var units = Units;

        if (ReferenceEquals(units, null))
        {
            throw new InvalidOperationException("Cannot convert or format a default Volume because units are not set.");
        }

        return units;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        if (Units is not { } units)
        {
            return 0;
        }

        var h0 = RepeatableHash64Provider.Default.GetRepeatableHashCode(GetBaseAmount(units));
        var h1 = UnitOfVolume.Microliter.GetRepeatableHashCode();
        return RepeatableHash64Provider.Default.CombineHashCodes(h0, h1);
    }

    /// <summary>Indicates whether <paramref name="left"/> is less than <paramref name="right"/>.</summary>
    public static bool operator <(Volume left, Volume right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is less than or equal to <paramref name="right"/>.</summary>
    public static bool operator <=(Volume left, Volume right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is greater than <paramref name="right"/>.</summary>
    public static bool operator >(Volume left, Volume right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is greater than or equal to <paramref name="right"/>.</summary>
    public static bool operator >=(Volume left, Volume right)
    {
        return left.CompareTo(right) >= 0;
    }
}
