// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Values.Primitives.Hashing;

namespace Axiotypic.Values.Units;

/// <summary>
/// A unit of measure for length. Equality compares the base-unit factor, name and abbreviation.
/// </summary>
public sealed class UnitOfLength : UnitOfMeasure<double>, IRepeatableHash64
{
    /// <summary>The kilometer, equal to 1,000,000 millimeters.</summary>
    public static readonly UnitOfLength Kilometer = new(1_000_000, "kilometer", "km");

    /// <summary>The meter, equal to 1,000 millimeters.</summary>
    public static readonly UnitOfLength Meter = new(1_000, "meter", "m");

    /// <summary>The centimeter, equal to 10 millimeters.</summary>
    public static readonly UnitOfLength Centimeter = new(10, "centimeter", "cm");

    /// <summary>The millimeter, the base unit used for length values.</summary>
    public static readonly UnitOfLength Millimeter = new(1, "millimeter", "mm");

    private UnitOfLength(double units, string name, string abbreviation) : base(units, name, abbreviation)
    {
    }

    /// <inheritdoc/>
    public override UnitOfMeasure<double> BaseUnitOfMeasure => Millimeter;

    /// <summary>
    /// Parses the abbreviation of a unit of length (for example, "mm", "cm", "m" or "km").
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a recognized abbreviation.</exception>
    public static UnitOfLength Parse(string abbreviation)
    {
        if (TryParse(abbreviation, out var unitOfLength))
        {
            return unitOfLength;
        }

        throw new ArgumentOutOfRangeException(nameof(abbreviation));
    }

    /// <summary>
    /// Parses the abbreviation of a unit of length (for example, "mm", "cm", "m" or "km").
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a recognized abbreviation.</exception>
    public static UnitOfLength Parse(ReadOnlySpan<char> abbreviation)
    {
        if (TryParse(abbreviation, out var unitOfLength))
        {
            return unitOfLength;
        }

        throw new ArgumentOutOfRangeException(nameof(abbreviation));
    }

    /// <summary>
    /// Attempts to parse the abbreviation of a unit of length.
    /// </summary>
    /// <returns><see langword="true"/> if a matching unit was found; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? abbreviation, [NotNullWhen(true)] out UnitOfLength? unitOfLength)
    {
        if (abbreviation is not null)
        {
            return TryParse(abbreviation.AsSpan(), out unitOfLength);
        }

        unitOfLength = null;
        return false;
    }

    /// <summary>
    /// Attempts to parse the abbreviation of a unit of length.
    /// </summary>
    /// <returns><see langword="true"/> if a matching unit was found; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> abbreviation, [NotNullWhen(true)] out UnitOfLength? unitOfLength)
    {
        unitOfLength = null;
        var trimmed = abbreviation.Trim();

        switch (trimmed.Length)
        {
            case 2 when trimmed[0] == 'm' && trimmed[1] == 'm':
                unitOfLength = Millimeter;
                break;
            case 2 when trimmed[0] == 'c' && trimmed[1] == 'm':
                unitOfLength = Centimeter;
                break;
            case 2:
            {
                if (trimmed[0] == 'k' && trimmed[1] == 'm')
                {
                    unitOfLength = Kilometer;
                }

                break;
            }
            case 1:
            {
                if (trimmed[0] == 'm')
                {
                    unitOfLength = Meter;
                }

                break;
            }

            default:
                break;
        }

        return unitOfLength is not null;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        // Hash the names that 0.20.0 and earlier releases gave, so that hashes stored then still match.
        var name = Name switch
        {
            "kilometer" => "kilometre",
            "meter" => "metre",
            "centimeter" => "centimetre",
            "millimeter" => "millimetre",
            _ => Name,
        };
        var h0 = RepeatableHash64Provider.Default.GetRepeatableHashCode(BaseUnits);
        var h1 = RepeatableHash64Provider.Default.GetRepeatableHashCode(Abbreviation);
        var h2 = RepeatableHash64Provider.Default.GetRepeatableHashCode(name);
        return RepeatableHash64Provider.Default.CombineHashCodes(h0, h1, h2);
    }
}

