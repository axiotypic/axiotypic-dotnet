// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="BinaryValue"/> values as Base64 text.
/// </summary>
public sealed class BinaryValueToBase64StringConverter : ValueConverter<BinaryValue, string>
{
    /// <summary>
    /// A shared instance of <see cref="BinaryValueToBase64StringConverter"/>.
    /// </summary>
    public static readonly BinaryValueToBase64StringConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="BinaryValueToBase64StringConverter"/>.
    /// </summary>
    public BinaryValueToBase64StringConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts a <see cref="BinaryValue"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static string ToStore(BinaryValue value)
    {
        return value.ToBase64String();
    }

    /// <summary>
    /// Converts a store value back to a <see cref="BinaryValue"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    /// <exception cref="FormatException"><paramref name="value"/> is not valid Base64 text.</exception>
    public static BinaryValue FromStore(string value)
    {
        return BinaryValue.FromBase64(value);
    }
}
