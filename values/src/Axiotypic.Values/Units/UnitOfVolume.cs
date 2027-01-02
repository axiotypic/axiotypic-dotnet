// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Hashing;

namespace Axiotypic.Values.Units;

/// <summary>
/// A unit of measure for volume. Equality compares the base-unit factor, name and abbreviation.
/// </summary>
public sealed class UnitOfVolume : UnitOfMeasure<double>, IRepeatableHash64
{
    /// <summary>The cubic meter, equal to 1,000,000,000 microliters.</summary>
    public static readonly UnitOfVolume CubicMeter = new(1000000000.000000, "cubic meter", "m³");

    /// <summary>The cubic centimeter, equal to 1,000 microliters.</summary>
    public static readonly UnitOfVolume CubicCentimeter = new(1000.000000, "cubic centimeter", "cm³");

    /// <summary>The cubic millimeter, equal to 1 microliter.</summary>
    public static readonly UnitOfVolume CubicMillimeter = new(1.000000, "cubic millimeter", "mm³");

    /// <summary>The liter, equal to 1,000,000 microliters.</summary>
    public static readonly UnitOfVolume Liter = new(1000000.000000, "liter", "L");

    /// <summary>The milliliter, equal to 1,000 microliters.</summary>
    public static readonly UnitOfVolume Milliliter = new(1000.000000, "milliliter", "mL");

    /// <summary>The microliter, the base unit used for volume values.</summary>
    public static readonly UnitOfVolume Microliter = new(1.000000, "microliter", "μL");

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitOfVolume"/> class.
    /// </summary>
    /// <param name="units">The number of microliters represented by one of these units.</param>
    /// <param name="name">The full name of the unit.</param>
    /// <param name="abbreviation">The abbreviation for the unit.</param>
    /// <exception cref="ArgumentOutOfRangeException">The scale factor must be finite and positive.</exception>
    public UnitOfVolume(double units, string name, string abbreviation) : base(units, name, abbreviation)
    {
        if (!double.IsFinite(units) || units <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(units), units, "The scale factor must be finite and positive.");
        }
    }

    /// <inheritdoc/>
    public override UnitOfMeasure<double> BaseUnitOfMeasure => Microliter;

    /// <summary>
    /// Parses the name of a unit of volume, such as "liter" or "cubic meter", or a symbol, such as "L", "mL", "cm³", "cc" or
    /// "m3". Names ignore case. Symbols are case-sensitive except that "L" can also be "l", including after a prefix.
    /// </summary>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    /// <exception cref="FormatException">The value is not a recognized unit.</exception>
    public static UnitOfVolume Parse(string nameOrAbbreviation)
    {
        ArgumentNullException.ThrowIfNull(nameOrAbbreviation);

        return Parse(nameOrAbbreviation.AsSpan());
    }

    /// <summary>
    /// Parses the name or the symbol of a unit of volume, as <see cref="Parse(string)"/> does.
    /// </summary>
    /// <exception cref="FormatException">The value is not a recognized unit.</exception>
    public static UnitOfVolume Parse(ReadOnlySpan<char> nameOrAbbreviation)
    {
        return TryParse(nameOrAbbreviation, out var unitOfVolume)
            ? unitOfVolume
            : throw new FormatException("Invalid unit of volume.");
    }

    /// <summary>
    /// Attempts to parse the name or the symbol of a unit of volume, as <see cref="Parse(string)"/> does.
    /// </summary>
    /// <returns><see langword="true"/> if a matching unit was found; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(
        [NotNullWhen(true)] string? nameOrAbbreviation,
        [NotNullWhen(true)] out UnitOfVolume? unitOfVolume)
    {
        return TryParse(nameOrAbbreviation.AsSpan(), out unitOfVolume);
    }

    /// <summary>
    /// Attempts to parse the name or the symbol of a unit of volume, as <see cref="Parse(string)"/> does.
    /// </summary>
    /// <returns><see langword="true"/> if a matching unit was found; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(
        ReadOnlySpan<char> nameOrAbbreviation,
        [NotNullWhen(true)] out UnitOfVolume? unitOfVolume)
    {
        var text = nameOrAbbreviation.Trim();

        unitOfVolume = text switch
        {
            "m³" or "m3" or "cbm" => CubicMeter,
            "cm³" or "cm3" or "cbcm" or "cc" => CubicCentimeter,
            "mm³" or "mm3" or "cbmm" => CubicMillimeter,
            "L" or "l" => Liter,
            "mL" or "ml" => Milliliter,
            "μL" or "μl" or "µL" or "µl" or "uL" or "ul" => Microliter,
            _ when IsName(text, "cubic meter", "cubic metre") => CubicMeter,
            _ when IsName(text, "cubic centimeter", "cubic centimetre") => CubicCentimeter,
            _ when IsName(text, "cubic millimeter", "cubic millimetre") => CubicMillimeter,
            _ when IsName(text, "liter", "litre") => Liter,
            _ when IsName(text, "milliliter", "millilitre") => Milliliter,
            _ when IsName(text, "microliter", "microlitre") => Microliter,
            _ => null,
        };

        return unitOfVolume is not null;

        static bool IsName(ReadOnlySpan<char> text, string name, string otherSpelling)
        {
            return text.Equals(name, StringComparison.OrdinalIgnoreCase)
                || text.Equals(otherSpelling, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        // Hash the names that 0.20.0 and earlier releases gave, so that hashes stored then still match.
        var name = Name switch
        {
            "cubic meter" => "cubic metre",
            "cubic centimeter" => "cubic centimetre",
            "cubic millimeter" => "cubic millimetre",
            "liter" => "litre",
            "milliliter" => "millilitre",
            "microliter" => "microlitre",
            _ => Name,
        };

        return UnitOfMeasureHash.Combine(this, name);
    }
}
