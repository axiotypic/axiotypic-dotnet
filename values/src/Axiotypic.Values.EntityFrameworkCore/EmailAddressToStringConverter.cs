// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="EmailAddress"/> values as text.
/// </summary>
public sealed class EmailAddressToStringConverter : ValueConverter<EmailAddress, string>
{
    /// <summary>
    /// A shared instance of <see cref="EmailAddressToStringConverter"/>.
    /// </summary>
    public static readonly EmailAddressToStringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="EmailAddressToStringConverter"/>.
    /// </summary>
    public EmailAddressToStringConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts an <see cref="EmailAddress"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static string ToStore(EmailAddress value)
    {
        return value.ToString(null, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Converts a store value back to an <see cref="EmailAddress"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    /// <exception cref="FormatException"><paramref name="value"/> is not valid text for the type.</exception>
    public static EmailAddress FromStore(string value)
    {
        return EmailAddress.Parse(value, CultureInfo.InvariantCulture);
    }
}
