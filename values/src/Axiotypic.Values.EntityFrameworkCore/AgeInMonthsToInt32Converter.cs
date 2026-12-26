// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="AgeInMonths"/> values as a 32-bit number of months.
/// </summary>
public sealed class AgeInMonthsToInt32Converter : ValueConverter<AgeInMonths, int>
{
    /// <summary>
    /// A shared instance of <see cref="AgeInMonthsToInt32Converter"/>.
    /// </summary>
    public static readonly AgeInMonthsToInt32Converter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="AgeInMonthsToInt32Converter"/>.
    /// </summary>
    public AgeInMonthsToInt32Converter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts an <see cref="AgeInMonths"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static int ToStore(AgeInMonths value)
    {
        return value.TotalMonths;
    }

    /// <summary>
    /// Converts a store value back to an <see cref="AgeInMonths"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    public static AgeInMonths FromStore(int value)
    {
        return new(value);
    }
}
