// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Values.Primitives.Hashing;

namespace Axiotypic.Values.Units;

/// <summary>
/// A unit of measure for volume. Equality compares the base-unit factor, name and abbreviation.
/// </summary>
public sealed class UnitOfVolume : UnitOfMeasure<double>, IRepeatableHash64
{
    /// <summary>The cubic metre, equal to 1,000,000,000 microlitres.</summary>
    public static readonly UnitOfVolume CubicMetre = new(1000000000.000000, "cubic metre", "m³");

    /// <summary>The cubic centimetre, equal to 1,000 microlitres.</summary>
    public static readonly UnitOfVolume CubicCentimetre = new(1000.000000, "cubic centimetre", "cm³");

    /// <summary>The cubic millimetre, equal to 1 microlitre.</summary>
    public static readonly UnitOfVolume CubicMillimetre = new(1.000000, "cubic millimetre", "mm³");

    /// <summary>The litre, equal to 1,000,000 microlitres.</summary>
    public static readonly UnitOfVolume Litre = new(1000000.000000, "litre", "L");

    /// <summary>The millilitre, equal to 1,000 microlitres.</summary>
    public static readonly UnitOfVolume Millilitre = new(1000.000000, "millilitre", "mL");

    /// <summary>The microlitre, the base unit used for volume values.</summary>
    public static readonly UnitOfVolume Microlitre = new(1.000000, "microlitre", "μL");

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitOfVolume"/> class.
    /// </summary>
    /// <param name="units">The number of microlitres represented by one of these units.</param>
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
    public override UnitOfMeasure<double> BaseUnitOfMeasure => Microlitre;

    /// <summary>
    /// Parses the name of a unit of volume, such as "litre" or "cubic meter", or a symbol, such as "L", "mL", "cm³", "cc" or
    /// "m3". Case is ignored in a name but not in a symbol, except that the litre can be "L" or "l".
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a recognized unit.</exception>
    public static UnitOfVolume Parse(string nameOrAbbreviation)
    {
        ArgumentException.ThrowIfNullOrEmpty(nameOrAbbreviation);

        return TryParse(nameOrAbbreviation, out var unitOfVolume)
            ? unitOfVolume
            : throw new ArgumentOutOfRangeException(nameof(nameOrAbbreviation));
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
            "m³" or "m3" or "cbm" => CubicMetre,
            "cm³" or "cm3" or "cbcm" or "cc" => CubicCentimetre,
            "mm³" or "mm3" or "cbmm" => CubicMillimetre,
            "L" or "l" => Litre,
            "mL" or "ml" => Millilitre,
            "μL" or "μl" or "µL" or "µl" or "uL" or "ul" => Microlitre,
            _ when IsName(text, "cubic metre", "cubic meter") => CubicMetre,
            _ when IsName(text, "cubic centimetre", "cubic centimeter") => CubicCentimetre,
            _ when IsName(text, "cubic millimetre", "cubic millimeter") => CubicMillimetre,
            _ when IsName(text, "litre", "liter") => Litre,
            _ when IsName(text, "millilitre", "milliliter") => Millilitre,
            _ when IsName(text, "microlitre", "microliter") => Microlitre,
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
        var h0 = RepeatableHash64Provider.Default.GetRepeatableHashCode(BaseUnits);
        var h1 = RepeatableHash64Provider.Default.GetRepeatableHashCode(Abbreviation);
        var h2 = RepeatableHash64Provider.Default.GetRepeatableHashCode(Name);
        return RepeatableHash64Provider.Default.CombineHashCodes(h0, h1, h2);
    }
}
