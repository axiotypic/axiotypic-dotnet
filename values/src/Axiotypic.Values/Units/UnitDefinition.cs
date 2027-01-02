// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>A catalog unit identified by its quantity kind and case-sensitive code.</summary>
public sealed record UnitDefinition
{
    internal UnitDefinition(QuantityKind kind, string code, int factor, ConversionKind conversionKind, string? symbol = null)
    {
        Kind = kind;
        Code = UnitCode.Parse(code, CultureInfo.InvariantCulture);
        Symbol = symbol ?? code;
        Factor = factor;
        ConversionKind = conversionKind;
    }

    /// <summary>The kind of quantity expressed by this unit.</summary>
    public QuantityKind Kind { get; }

    /// <summary>The unit code used for interchange.</summary>
    public UnitCode Code { get; }

    /// <summary>The display symbol, which may differ from the code.</summary>
    public string Symbol { get; }

    /// <summary>The operation supported by this unit.</summary>
    public ConversionKind ConversionKind { get; }

    // Number of the catalog's smallest units of this kind per unit.
    internal int Factor { get; }

    /// <inheritdoc/>
    public bool Equals(UnitDefinition? other) => other is not null && Kind == other.Kind && Code == other.Code;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Kind, Code);
}
