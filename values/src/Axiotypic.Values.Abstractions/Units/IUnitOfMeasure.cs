// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>
/// Defines a unit of measure that quantities of type <typeparamref name="T"/> can be
/// expressed in, identified by name and abbreviation and convertible to a base unit.
/// </summary>
/// <typeparam name="T">The numeric type used to express amounts.</typeparam>
public interface IUnitOfMeasure<T>
    where T : IEquatable<T>, IComparable<T>
{
    /// <summary>
    /// Gets the quantity represented by the unit of measure in base units.
    /// </summary>
    T BaseUnits { get; }

    /// <summary>
    /// Gets the standard name (in English) of the unit of measure.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the standard abbreviation of the unit of measure.
    /// </summary>
    string Abbreviation { get; }

    /// <summary>
    /// Gets the unit that <see cref="BaseUnits"/> counts. Its own <see cref="BaseUnits"/> is 1.
    /// </summary>
    IUnitOfMeasure<T> BaseUnitOfMeasure { get; }
}
