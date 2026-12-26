// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Units;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="Length"/> values as a number of millimeters.
/// </summary>
public sealed class LengthToDoubleConverter : ValueConverter<Length, double>
{
    /// <summary>
    /// A shared instance of <see cref="LengthToDoubleConverter"/>.
    /// </summary>
    public static readonly LengthToDoubleConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="LengthToDoubleConverter"/>.
    /// </summary>
    public LengthToDoubleConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts a <see cref="Length"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static double ToStore(Length value)
    {
        return value.Millimeters;
    }

    /// <summary>
    /// Converts a store value back to a <see cref="Length"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The stored number of millimeters is not finite.</exception>
    public static Length FromStore(double value)
    {
        return Length.FromMillimeters(value);
    }
}
