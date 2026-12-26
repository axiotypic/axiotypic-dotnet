// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Units;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="Mass"/> values as a number of grams.
/// </summary>
public sealed class MassToDoubleConverter : ValueConverter<Mass, double>
{
    /// <summary>
    /// A shared instance of <see cref="MassToDoubleConverter"/>.
    /// </summary>
    public static readonly MassToDoubleConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="MassToDoubleConverter"/>.
    /// </summary>
    public MassToDoubleConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts a <see cref="Mass"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static double ToStore(Mass value)
    {
        return value.Grams;
    }

    /// <summary>
    /// Converts a store value back to a <see cref="Mass"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The stored number of grams is not finite.</exception>
    public static Mass FromStore(double value)
    {
        return Mass.FromGrams(value);
    }
}
