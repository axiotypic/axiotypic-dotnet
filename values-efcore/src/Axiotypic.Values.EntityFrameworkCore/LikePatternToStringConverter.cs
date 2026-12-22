// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Values.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="LikePattern"/> values as text.
/// </summary>
public sealed class LikePatternToStringConverter : ValueConverter<LikePattern, string>
{
    /// <summary>
    /// A shared instance of <see cref="LikePatternToStringConverter"/>.
    /// </summary>
    public static readonly LikePatternToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="LikePatternToStringConverter"/>.
    /// </summary>
    public LikePatternToStringConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts a <see cref="LikePattern"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static string ToStore(LikePattern value)
    {
        return value.ToString(null, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Converts a store value back to a <see cref="LikePattern"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    /// <exception cref="FormatException"><paramref name="value"/> is not valid text for the type.</exception>
    public static LikePattern FromStore(string value)
    {
        return LikePattern.Parse(value, CultureInfo.InvariantCulture);
    }
}
