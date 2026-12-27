// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="AgeInMonths"/> values as a 16-bit number of months.
/// </summary>
public sealed class AgeInMonthsToInt16Converter : ValueConverter<AgeInMonths, short>
{
    /// <summary>
    /// A shared instance of <see cref="AgeInMonthsToInt16Converter"/>.
    /// </summary>
    public static readonly AgeInMonthsToInt16Converter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="AgeInMonthsToInt16Converter"/>.
    /// </summary>
    public AgeInMonthsToInt16Converter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts an <see cref="AgeInMonths"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    /// <exception cref="OverflowException">The total is below -32,768 or above 32,767 months.</exception>
    public static short ToStore(AgeInMonths value)
    {
        return checked((short)value.TotalMonths);
    }

    /// <summary>
    /// Converts a store value back to an <see cref="AgeInMonths"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    public static AgeInMonths FromStore(short value)
    {
        return new(value);
    }
}
