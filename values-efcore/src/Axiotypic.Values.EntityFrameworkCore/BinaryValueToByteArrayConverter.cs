// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Values.EntityFrameworkCore;

/// <summary>
/// Stores <see cref="BinaryValue"/> values as bytes.
/// </summary>
public sealed class BinaryValueToByteArrayConverter : ValueConverter<BinaryValue, byte[]>
{
    /// <summary>
    /// A shared instance of <see cref="BinaryValueToByteArrayConverter"/>.
    /// </summary>
    public static readonly BinaryValueToByteArrayConverter Default = new();

    /// <summary>
    /// Initializes a new instance of <see cref="BinaryValueToByteArrayConverter"/>.
    /// </summary>
    public BinaryValueToByteArrayConverter()
        : base(value => ToStore(value), value => FromStore(value))
    {
    }

    /// <summary>
    /// Converts a <see cref="BinaryValue"/> to its store form.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The store form of <paramref name="value"/>.</returns>
    public static byte[] ToStore(BinaryValue value)
    {
        return value.ToArray();
    }

    /// <summary>
    /// Converts a store value back to a <see cref="BinaryValue"/>.
    /// </summary>
    /// <param name="value">The stored value.</param>
    /// <returns>The value that <paramref name="value"/> stores.</returns>
    public static BinaryValue FromStore(byte[] value)
    {
        return new(value);
    }
}
