// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values.Units;

/// <summary>Resolves a finite set of case-sensitive UCUM codes by quantity kind.</summary>
public sealed class UnitCatalogue
{
    private readonly UnitDefinition[] units =
    [
        KnownUnits.Second, KnownUnits.Minute, KnownUnits.Hour,
        KnownUnits.Millimetre, KnownUnits.Centimetre, KnownUnits.Metre, KnownUnits.Kilometre,
        KnownUnits.Gram, KnownUnits.Kilogram,
        KnownUnits.One, KnownUnits.Fraction, KnownUnits.Percent, KnownUnits.Celsius,
    ];

    private UnitCatalogue() { }

    /// <summary>The catalogue containing the definitions in <see cref="KnownUnits"/>.</summary>
    public static UnitCatalogue Default { get; } = new();

    /// <summary>Finds the definition for the given quantity kind and unit code.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unspecified or unknown.</exception>
    /// <exception cref="ArgumentException">The code is uninitialised or belongs to another kind.</exception>
    /// <exception cref="NotSupportedException">The catalogue does not contain this code.</exception>
    public UnitDefinition Resolve(QuantityKind kind, UnitCode code)
    {
        if (TryResolve(kind, code, out var definition, out var error))
        {
            return definition;
        }

        throw error == UnitResolutionError.WrongKind
            ? new ArgumentException($"Unit '{code}' does not express {kind}.", nameof(code))
            : new NotSupportedException($"Unit '{code}' is not in the catalogue.");
    }

    /// <summary>Looks up a code and distinguishes unsupported codes from incompatible kinds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unspecified or unknown.</exception>
    /// <exception cref="ArgumentException">The code is uninitialised.</exception>
    public bool TryResolve(QuantityKind kind, UnitCode code,
        [NotNullWhen(true)] out UnitDefinition? definition, out UnitResolutionError error)
    {
        if (kind == QuantityKind.Unspecified || !Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Expected a defined quantity kind.");
        }

        if (code == default)
        {
            throw new ArgumentException("Expected an initialised unit code.", nameof(code));
        }

        error = UnitResolutionError.UnsupportedCode;
        foreach (var unit in units)
        {
            if (unit.Code != code)
            {
                continue;
            }

            if (unit.Kind == kind)
            {
                definition = unit;
                error = UnitResolutionError.None;
                return true;
            }

            // The same code can have several meanings, as with counts and fractions.
            error = UnitResolutionError.WrongKind;
        }

        definition = null;
        return false;
    }
}
