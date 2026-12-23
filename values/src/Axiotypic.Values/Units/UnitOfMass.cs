// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Values.Primitives.Hashing;

namespace Axiotypic.Values.Units;

/// <summary>
/// A unit of measure for mass. Equality compares the base-unit factor, name and abbreviation.
/// </summary>
public sealed class UnitOfMass : UnitOfMeasure<double>, IRepeatableHash64
{
    /// <summary>The gram, the base unit used for mass values.</summary>
    public static readonly UnitOfMass Gram = new(1, "Gram", "g");

    /// <summary>The kilogram, equal to 1,000 grams.</summary>
    public static readonly UnitOfMass Kilogram = new(1000, "Kilogram", "kg");

    /// <summary>The milligram, equal to 0.001 grams.</summary>
    public static readonly UnitOfMass Milligram = new(0.001, "Milligram", "mg");

    /// <summary>The avoirdupois ounce, equal to 28.349523125 grams.</summary>
    public static readonly UnitOfMass Ounce = new(28.349523125, "Ounce", "oz");

    /// <summary>The avoirdupois pound, equal to 453.59237 grams.</summary>
    public static readonly UnitOfMass Pound = new(453.59237, "Pound", "lb");

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitOfMass"/> class.
    /// </summary>
    /// <param name="units">The number of grams represented by one of these units.</param>
    /// <param name="name">The full name of the unit.</param>
    /// <param name="abbreviation">The abbreviation for the unit.</param>
    /// <exception cref="ArgumentOutOfRangeException">The scale factor must be finite and positive.</exception>
    public UnitOfMass(double units, string name, string abbreviation) : base(units, name, abbreviation)
    {
        if (!double.IsFinite(units) || units <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(units), units, "The scale factor must be finite and positive.");
        }
    }

    /// <inheritdoc/>
    public override UnitOfMeasure<double> BaseUnitOfMeasure => Gram;

    /// <summary>
    /// Parses the abbreviation of a unit of mass (for example, "g", "kg", "mg", "oz" or "lb").
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a recognized abbreviation.</exception>
    public static UnitOfMass Parse(string abbreviation)
    {
        if (TryParse(abbreviation, out var unitOfMass))
        {
            return unitOfMass;
        }

        throw new ArgumentOutOfRangeException(nameof(abbreviation));
    }

    /// <summary>
    /// Parses the abbreviation of a unit of mass (for example, "g", "kg", "mg", "oz" or "lb").
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a recognized abbreviation.</exception>
    public static UnitOfMass Parse(ReadOnlySpan<char> abbreviation)
    {
        if (TryParse(abbreviation, out var unitOfMass))
        {
            return unitOfMass;
        }

        throw new ArgumentOutOfRangeException(nameof(abbreviation));
    }

    /// <summary>
    /// Attempts to parse the abbreviation of a unit of mass.
    /// </summary>
    /// <returns><see langword="true"/> if a matching unit was found; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? abbreviation, [NotNullWhen(true)] out UnitOfMass? unitOfMass)
    {
        if (abbreviation is not null)
        {
            return TryParse(abbreviation.AsSpan(), out unitOfMass);
        }

        unitOfMass = null;
        return false;
    }

    /// <summary>
    /// Attempts to parse the abbreviation of a unit of mass.
    /// </summary>
    /// <returns><see langword="true"/> if a matching unit was found; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> abbreviation, [NotNullWhen(true)] out UnitOfMass? unitOfMass)
    {
        unitOfMass = null;
        var trimmed = abbreviation.Trim();

        switch (trimmed.Length)
        {
            case 1:
            {
                if (trimmed[0] == 'g')
                {
                    unitOfMass = Gram;
                }

                break;
            }
            case 2 when trimmed[0] == 'k' && trimmed[1] == 'g':
                unitOfMass = Kilogram;
                break;
            case 2 when trimmed[0] == 'm' && trimmed[1] == 'g':
                unitOfMass = Milligram;
                break;
            case 2 when trimmed[0] == 'l' && trimmed[1] == 'b':
                unitOfMass = Pound;
                break;
            case 2:
            {
                if (trimmed[0] == 'o' && trimmed[1] == 'z')
                {
                    unitOfMass = Ounce;
                }

                break;
            }

            default:
                break;
        }

        return unitOfMass is not null;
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
