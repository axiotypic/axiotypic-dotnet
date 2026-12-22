// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="DateMonthOnly"/> values as the first day of the month.
/// </summary>
public sealed class DateMonthOnlyToDateOnlyConverter : ValueConverter<DateMonthOnly, DateOnly>
{
    /// <summary>
    /// A shared instance of <see cref="DateMonthOnlyToDateOnlyConverter"/>.
    /// </summary>
    public static readonly DateMonthOnlyToDateOnlyConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="DateMonthOnlyToDateOnlyConverter"/>.
    /// </summary>
    public DateMonthOnlyToDateOnlyConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts a <see cref="DateMonthOnly"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static DateOnly ToStore(DateMonthOnly value)
    {
        return value.StartOfMonth;
    }

    /// <summary>
    /// Converts a store value back to a <see cref="DateMonthOnly"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    public static DateMonthOnly FromStore(DateOnly value)
    {
        return new(value);
    }
}
