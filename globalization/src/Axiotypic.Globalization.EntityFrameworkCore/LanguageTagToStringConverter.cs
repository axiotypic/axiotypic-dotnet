// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Globalization.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="LanguageTag"/> values as text in conventional case, such as <c>en-GB</c>.
/// </summary>
public sealed class LanguageTagToStringConverter : ValueConverter<LanguageTag, string>
{
    /// <summary>
    /// A shared instance of <see cref="LanguageTagToStringConverter"/>.
    /// </summary>
    public static readonly LanguageTagToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="LanguageTagToStringConverter"/>.
    /// </summary>
    public LanguageTagToStringConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts a <see cref="LanguageTag"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    /// <exception cref="InvalidOperationException">The default tag has no valid store form.</exception>
    public static string ToStore(LanguageTag value)
    {
        if (value.Length == 0)
        {
            throw new InvalidOperationException("An empty language tag cannot be stored. Use a nullable property for a missing tag.");
        }

        return value.ToStringFormatted();
    }

    /// <summary>
    /// Converts a store value back to a <see cref="LanguageTag"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    /// <exception cref="FormatException"><paramref name="value"/> is not valid text for the type.</exception>
    public static LanguageTag FromStore(string value)
    {
        return LanguageTag.Parse(value, CultureInfo.InvariantCulture);
    }
}
