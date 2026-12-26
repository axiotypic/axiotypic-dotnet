// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="YearDate"/> values as text.
/// </summary>
public sealed class YearDateToStringConverter : ValueConverter<YearDate, string>
{
    /// <summary>
    /// A shared instance of <see cref="YearDateToStringConverter"/>.
    /// </summary>
    public static readonly YearDateToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="YearDateToStringConverter"/>.
    /// </summary>
    public YearDateToStringConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts a <see cref="YearDate"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static string ToStore(YearDate value)
    {
        return value.ToString(null, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Converts a store value back to a <see cref="YearDate"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    /// <exception cref="FormatException"><paramref name="value"/> is not valid text for the type.</exception>
    public static YearDate FromStore(string value)
    {
        return YearDate.Parse(value, CultureInfo.InvariantCulture);
    }
}
