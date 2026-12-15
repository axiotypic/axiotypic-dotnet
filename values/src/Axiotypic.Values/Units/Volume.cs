// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Values.Primitives.Hashing;

namespace Axiotypic.Values.Units;

/// <summary>
/// Represents a volume quantity, stored as an <see cref="Amount"/> together with the
/// <see cref="UnitOfVolume"/> in which the amount is expressed.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Volume : IQuantity<double, UnitOfVolume>, IComparable<Volume>, IRepeatableHash64
{
    private Volume(double amount, UnitOfVolume measure)
    {
        ArgumentNullException.ThrowIfNull(measure);

        if (!double.IsFinite(amount) || !double.IsFinite(amount * measure.BaseUnits))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Volume must be finite and representable in base units.");
        }

        Amount = amount == 0d ? 0d : amount;
        Units = measure;
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in cubic metres.
    /// </summary>
    public static Volume CubicMetre(double amount)
    {
        return new Volume(amount, UnitOfVolume.CubicMetre);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in cubic centimetres.
    /// </summary>
    public static Volume CubicCentimetre(double amount)
    {
        return new Volume(amount, UnitOfVolume.CubicCentimetre);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in litres.
    /// </summary>
    public static Volume Litre(double amount)
    {
        return new Volume(amount, UnitOfVolume.Litre);
    }

    /// <summary>
    /// Creates a <see cref="Volume"/> with the given amount expressed in millilitres.
    /// </summary>
    public static Volume Millilitre(double amount)
    {
        return new Volume(amount, UnitOfVolume.Millilitre);
    }

    /// <summary>
    /// Gets the amount of the quantity in <see cref="Units"/>.
    /// </summary>
    public double Amount { get; }

    /// <summary>
    /// Gets the units in which <see cref="Amount"/> is expressed.
    /// </summary>
    public UnitOfVolume Units { get; }

    /// <summary>
    /// Returns the volume expressed in the given <paramref name="unitOfVolume"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfVolume"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This <see cref="Volume"/> is the default value and has no units.</exception>
    public double ConvertValueTo(UnitOfVolume unitOfVolume)
    {
        ArgumentNullException.ThrowIfNull(unitOfVolume);

        var units = GetRequiredUnits();

        if (unitOfVolume == units)
        {
            return Amount;
        }

        return (Amount * units.BaseUnits) / unitOfVolume.BaseUnits;
    }

    /// <inheritdoc/>
    public bool Equals(Volume other)
    {
        if (Units is null || other.Units is null)
        {
            return Units is null && other.Units is null;
        }

        return (Amount * Units.BaseUnits) == (other.Amount * other.Units.BaseUnits);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        if (Units is not { } units)
        {
            return 0;
        }

        var baseUnits = Amount * units.BaseUnits;
        if (baseUnits == 0d)
        {
            baseUnits = 0d;
        }

        return HashCode.Combine(baseUnits, UnitOfVolume.Microlitre);
    }

    /// <summary>
    /// Compares this volume to <paramref name="other"/> by converting both amounts to
    /// the common base unit before comparing.
    /// </summary>
    public int CompareTo(Volume other)
    {
        if (Units is null)
        {
            return other.Units is null ? 0 : -1;
        }

        if (other.Units is null)
        {
            return 1;
        }

        return (Amount * Units.BaseUnits).CompareTo(other.Amount * other.Units.BaseUnits);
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
    /// Formats the volume in its current <see cref="Units"/> using the given format and format provider,
    /// or returns an empty string if this is the default value.
    /// </summary>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return Units is { } units ? ToString(format, formatProvider, units) : string.Empty;
    }

    /// <summary>
    /// Formats the volume in the given <paramref name="unitOfMass"/> using the supplied
    /// format and format provider, appending the unit's abbreviation.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfMass"/> is <see langword="null"/>.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider, UnitOfVolume unitOfMass)
    {
        ArgumentNullException.ThrowIfNull(unitOfMass);
        return ConvertValueTo(unitOfMass).ToString(format, formatProvider) + " " + unitOfMass.Abbreviation;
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

        var baseUnits = Amount * units.BaseUnits;
        if (baseUnits == 0d)
        {
            baseUnits = 0d;
        }

        var h0 = RepeatableHash64Provider.Default.GetRepeatableHashCode(baseUnits);
        var h1 = UnitOfVolume.Microlitre.GetRepeatableHashCode();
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
