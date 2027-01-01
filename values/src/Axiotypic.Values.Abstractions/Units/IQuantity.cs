// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>
/// Represents a physical quantity with an <see cref="Amount"/> measured in specific
/// <see cref="Units"/>.
/// </summary>
/// <typeparam name="TAmount">The numeric type used to express the amount.</typeparam>
/// <typeparam name="TUnits">The unit of measure type.</typeparam>
public interface IQuantity<TAmount, TUnits> : IFormattable
    where TAmount : IEquatable<TAmount>, IComparable<TAmount>
    where TUnits : IUnitOfMeasure<TAmount>
{
    /// <summary>Gets the numeric amount of this quantity.</summary>
    TAmount Amount { get; }

    /// <summary>
    /// Gets the unit of measure for this quantity, or <see langword="null"/> if the quantity has none, as an
    /// uninitialized value can.
    /// </summary>
    /// <remarks>
    /// An implementation that always has units can declare the property without the <c>?</c>. If
    /// <typeparamref name="TUnits"/> is a value type, this never returns <see langword="null"/>.
    /// </remarks>
    TUnits? Units { get; }

    /// <summary>
    /// Formats the quantity as a string, converting the amount to the specified
    /// <paramref name="units"/>.
    /// </summary>
    string ToString(string? format, IFormatProvider? formatProvider, TUnits units);
}
