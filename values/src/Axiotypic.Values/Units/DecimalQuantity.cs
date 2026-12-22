// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>A decimal amount in a resolved unit. Equality compares the stored amount and unit without conversion.</summary>
public sealed record DecimalQuantity
{
    /// <summary>Creates a quantity, preserving the supplied amount and unit.</summary>
    /// <exception cref="ArgumentNullException">The unit is null.</exception>
    public DecimalQuantity(decimal amount, UnitDefinition unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        Amount = amount;
        Unit = unit;
    }

    /// <summary>The amount expressed in <see cref="Unit"/>.</summary>
    public decimal Amount { get; }

    /// <summary>The resolved unit of the amount.</summary>
    public UnitDefinition Unit { get; }
}
