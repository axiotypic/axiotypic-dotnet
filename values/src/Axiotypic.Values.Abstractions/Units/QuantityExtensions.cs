// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>
/// Provides extension methods for formatting <see cref="IQuantity{TAmount, TUnits}"/> values.
/// </summary>
public static class QuantityExtensions
{
    /// <summary>
    /// Formats <paramref name="quantity"/> using the current culture, converting the amount
    /// to the specified <paramref name="units"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The quantity or the requested units are null.</exception>
    public static string ToString<TAmount, TUnits>(this IQuantity<TAmount, TUnits> quantity, TUnits units)
        where TAmount : IEquatable<TAmount>, IComparable<TAmount>
        where TUnits : IUnitOfMeasure<TAmount>
    {
        return quantity.ToString(null, units);
    }

    /// <summary>
    /// Formats <paramref name="quantity"/> using the specified <paramref name="format"/> and
    /// the current culture, converting the amount to the specified <paramref name="units"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The quantity or the requested units are null.</exception>
    public static string ToString<TAmount, TUnits>(this IQuantity<TAmount, TUnits> quantity, string? format, TUnits units)
        where TAmount : IEquatable<TAmount>, IComparable<TAmount>
        where TUnits : IUnitOfMeasure<TAmount>
    {
        ArgumentNullException.ThrowIfNull(quantity);
        ArgumentNullException.ThrowIfNull(units);
        return quantity.ToString(format, CultureInfo.CurrentCulture, units);
    }

    /// <summary>
    /// Formats <paramref name="quantity"/> using the invariant culture and the quantity's own units.
    /// </summary>
    /// <exception cref="ArgumentNullException">The quantity is null.</exception>
    public static string ToStringInvariant<TAmount, TUnits>(this IQuantity<TAmount, TUnits> quantity)
        where TAmount : IEquatable<TAmount>, IComparable<TAmount>
        where TUnits : IUnitOfMeasure<TAmount>
    {
        ArgumentNullException.ThrowIfNull(quantity);
        var units = quantity.Units;
        return units is null
            ? quantity.ToString(null, CultureInfo.InvariantCulture)
            : quantity.ToString(null, CultureInfo.InvariantCulture, units);
    }

    /// <summary>
    /// Formats <paramref name="quantity"/> using the invariant culture, converting the amount
    /// to the specified <paramref name="units"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The quantity or the requested units are null.</exception>
    public static string ToStringInvariant<TAmount, TUnits>(this IQuantity<TAmount, TUnits> quantity, TUnits units)
        where TAmount : IEquatable<TAmount>, IComparable<TAmount>
        where TUnits : IUnitOfMeasure<TAmount>
    {
        ArgumentNullException.ThrowIfNull(quantity);
        ArgumentNullException.ThrowIfNull(units);
        return quantity.ToString(null, CultureInfo.InvariantCulture, units);
    }
}
