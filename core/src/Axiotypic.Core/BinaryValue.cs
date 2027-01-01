// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic;

/// <summary>
/// An immutable binary data value.
/// </summary>
[JsonConverter(typeof(JsonStringBinaryValueBase64Converter))]
public readonly partial record struct BinaryValue : ISpanFormattable, IUtf8SpanFormattable, IRepeatableHash64
{
    private readonly ReadOnlyMemory<byte> _value;

    /// <summary>
    /// An empty <see cref="BinaryValue"/> (zero-length).
    /// </summary>
    public static readonly BinaryValue Empty;

    /// <summary>
    /// Initializes a new <see cref="BinaryValue"/> with a copy of an array of bytes.
    /// </summary>
    public BinaryValue(byte[] value) : this(value, StorageMode.Copy)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="BinaryValue"/> with a copy of a span of bytes.
    /// </summary>
    public BinaryValue(ReadOnlySpan<byte> value)
    {
        _value = value.ToArray();
    }

    private BinaryValue(byte[] value, StorageMode mode)
    {
        _value = mode == StorageMode.Share ? value : value.AsSpan().ToArray();
    }

    /// <summary>
    /// Gets the number of bytes in the value.
    /// </summary>
    public int Length => _value.Length;

    /// <summary>
    /// Gets the number of bits in the value.
    /// </summary>
    /// <exception cref="OverflowException">The number of bits exceeds <see cref="int.MaxValue"/>.</exception>
    public int BitLength => checked(Length * 8);

    /// <summary>
    /// Returns a read-only view of the bytes. The caller must leave the shared storage unchanged.
    /// </summary>
    public ReadOnlyMemory<byte> AsMemory()
    {
        return _value;
    }

    /// <summary>
    /// Returns a <see cref="ReadOnlySpan{T}"/> view over the underlying bytes.
    /// </summary>
    public ReadOnlySpan<byte> AsSpan()
    {
        return _value.Span;
    }

    /// <summary>
    /// Returns a copy of the value as an array.
    /// </summary>
    public byte[] ToArray()
    {
        return _value.ToArray();
    }

    /// <summary>
    /// Returns <see langword="true"/> if the byte sequences are equal.
    /// </summary>
    public bool Equals(BinaryValue other)
    {
        return _value.Span.SequenceEqual(other._value.Span);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        // A per-process seed makes precomputed collisions less useful against dictionaries.
        var c = new HashCode();
        c.AddBytes(_value.Span);
        return c.ToHashCode();
    }

    /// <summary>
    /// Creates a random binary value with the specified number of bytes.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    public static BinaryValue GetRandomValue(int length = 64)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        var buffer = new byte[length];
        RandomNumberGenerator.Fill(buffer);
        return new(buffer, StorageMode.Share);
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <inheritdoc cref="AsMemory"/>
    public static explicit operator ReadOnlyMemory<byte>(BinaryValue value)
    {
        return value.AsMemory();
    }

    /// <summary>
    /// Returns a <see cref="ReadOnlySpan{T}"/> view over the underlying bytes.
    /// </summary>
    public static explicit operator ReadOnlySpan<byte>(BinaryValue value)
    {
        return value.AsSpan();
    }

#pragma warning restore CA2225 // Operator overloads have named alternates

    internal static BinaryValue CreateUnsafe(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (bytes.Length == 0)
        {
            return Empty;
        }

        return new(bytes, StorageMode.Share);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(this);
    }
}
