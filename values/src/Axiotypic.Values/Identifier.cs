// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values.Runtime.InteropServices;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// An ASCII identifier, optionally prefixed by a short tag separated with <see cref="PrefixDelimiter"/>.
/// </summary>
/// <remarks>
/// The identifier has <see cref="MinIdLength"/> to <see cref="MaxIdLength"/> letters and digits. A prefix has
/// <see cref="MinPrefixLength"/> to <see cref="MaxPrefixLength"/> letters, digits and underscores, and cannot start
/// with an underscore. The last underscore in the text is the delimiter.
/// </remarks>
[EquatableValue]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<Identifier, AsciiString>))]
[StructLayout(LayoutKind.Sequential)]
public readonly partial struct Identifier : IEquatableValue<Identifier, AsciiString>,
    IIdentifier<Identifier>,
    IEquatable<string>,
    IUtf8SpanSerializable<Identifier>,
    IRepeatableHash64
{
    /// <summary>
    /// The default length used for newly generated identifiers, excluding any prefix.
    /// </summary>
    public const int DefaultLength = 48;

    /// <summary>
    /// The minimum length of an identifier, excluding the prefix.
    /// </summary>
    public const int MinIdLength = 12;

    /// <summary>
    /// The maximum length of an identifier, excluding the prefix.
    /// </summary>
    public const int MaxIdLength = 256;

    /// <summary>
    /// The minimum length of a prefix.
    /// </summary>
    public const int MinPrefixLength = 2;

    /// <summary>
    /// The maximum length of a prefix.
    /// </summary>
    public const int MaxPrefixLength = 23;

    /// <summary>
    /// The maximum total length of an identifier, including any prefix and delimiter.
    /// </summary>
    public const int MaxLength = MaxPrefixLength + 1 + MaxIdLength;

    /// <summary>
    /// Gets the maximum number of characters required when serializing an <see cref="Identifier"/> as text.
    /// </summary>
    public static int MaxSerializedCharLength => MaxLength;

    /// <summary>
    /// Gets the maximum number of bytes required when serializing an <see cref="Identifier"/> as UTF-8.
    /// </summary>
    public static int MaxSerializedByteLength => MaxLength;

    /// <summary>
    /// The character used to separate the prefix from the identifier value.
    /// </summary>
    public const char PrefixDelimiter = '_';

    private const int ValidIdByteCount = 62;

    private static ReadOnlySpan<byte> ValidIdBytes => "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"u8;

    private static ReadOnlySpan<byte> ValidPrefixBytes => "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_"u8;

    private static readonly SearchValues<byte> s_validPrefixBytes = SearchValues.Create(ValidPrefixBytes);

    /// <summary>
    /// An empty <see cref="Identifier"/>, which is the default value.
    /// </summary>
    /// <remarks>
    /// Empty text is not a valid <see cref="Identifier"/>. The JSON and EF Core converters refuse to write this value, because
    /// they could not read it back. Use a nullable property for an optional identifier.
    /// </remarks>
    public static readonly Identifier Empty;

    /// <summary>
    /// Gets a value indicating whether this is an identifier, rather than <see cref="Empty"/>.
    /// </summary>
    public bool IsInitialized => !_value.IsEmpty;

    /// <summary>
    /// Gets the total number of ASCII characters in the identifier, including any prefix.
    /// </summary>
    public int Length => _value.Length;

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> satisfies the prefix and identifier length and character rules for an <see cref="Identifier"/>.
    /// </summary>
    public static bool IsValidValue(AsciiString value)
    {
        return IsValidAscii(value.AsSpan());
    }

    private static bool IsValidAscii(ReadOnlySpan<AsciiChar> value)
    {
        if (value.Length is < MinIdLength or > MaxLength)
        {
            return false;
        }

        var delimiter = value.LastIndexOf((AsciiChar)PrefixDelimiter);
        if (delimiter >= 0 && !IsValidPrefix(value[..delimiter].AsBytes()))
        {
            return false;
        }

        var id = value[(delimiter + 1)..];
        return id.Length is >= MinIdLength and <= MaxIdLength && id.ContainsOnlyAsciiLettersOrDigits();
    }

    /// <summary>
    /// Returns <see langword="true"/> if the supplied character span is a valid <see cref="Identifier"/>.
    /// </summary>
    public static bool IsValid(ReadOnlySpan<char> id)
    {
        if (id.Length is < MinIdLength or > MaxLength)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[id.Length];
        return Ascii.FromUtf16(id, bytes, out _) == OperationStatus.Done
            && IsValidAscii(ValuesMarshal.AsAsciiChars(bytes));
    }

    /// <summary>
    /// Splits the supplied identifier into its prefix and identifier portions on the last <see cref="PrefixDelimiter"/>;
    /// when no delimiter is present the prefix is empty and the entire input is treated as the id.
    /// </summary>
    public static (ReadOnlyMemory<char> prefix, ReadOnlyMemory<char> id) Split(ReadOnlyMemory<char> uid)
    {
        if (uid.IsEmpty)
        {
            return (null, uid);
        }

        var i = uid.Span.LastIndexOf(PrefixDelimiter);

        if (i < 0)
        {
            return (null, uid);
        }

        return (prefix: uid[..i], id: uid[(i + 1)..]);
    }

    private static bool IsValidPrefix(ReadOnlySpan<byte> prefix)
    {
        return prefix.Length is >= MinPrefixLength and <= MaxPrefixLength
            && prefix[0] != (byte)PrefixDelimiter && !prefix.ContainsAnyExcept(s_validPrefixBytes);
    }

    /// <summary>
    /// Creates a new <see cref="Identifier"/> of default length with a random value.
    /// </summary>
    public static Identifier New()
    {
        return New(DefaultLength);
    }

    /// <summary>
    /// Creates a new <see cref="Identifier"/> of the specified length with a random value.
    /// </summary>
    /// <param name="length">The number of random characters.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is outside the range <see cref="MinIdLength"/>
    /// through <see cref="MaxIdLength"/>.</exception>
    public static Identifier New(int length)
    {
        Guard.IsBetweenOrEqualTo(length, MinIdLength, MaxIdLength);
        return New(length, ReadOnlySpan<byte>.Empty);
    }

    /// <summary>
    /// Creates a new <see cref="Identifier"/> with the given prefix and a random value.
    /// </summary>
    /// <param name="prefix">The prefix to use.</param>
    /// <exception cref="ArgumentException">The prefix is not empty and is not valid.</exception>
    public static Identifier New(ReadOnlySpan<char> prefix)
    {
        return New(DefaultLength, prefix);
    }

    /// <summary>
    /// Creates a new <see cref="Identifier"/> with the given prefix and a random value of the specified length.
    /// </summary>
    /// <param name="idLength">The number of random characters, excluding the prefix and its delimiter.</param>
    /// <param name="prefix">The prefix to use.</param>
    /// <returns>A new <see cref="Identifier"/> with the given prefix and a random value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="idLength"/> is outside the range <see cref="MinIdLength"/>
    /// through <see cref="MaxIdLength"/>.</exception>
    /// <exception cref="ArgumentException">The prefix is not empty and is not valid.</exception>
    public static Identifier New(int idLength, ReadOnlySpan<char> prefix)
    {
        Guard.IsBetweenOrEqualTo(idLength, MinIdLength, MaxIdLength);

        Span<byte> utf8 = stackalloc byte[MaxPrefixLength];
        return Create(idLength, EncodePrefix(prefix, utf8), nameof(prefix));
    }

    private static ReadOnlySpan<byte> EncodePrefix(ReadOnlySpan<char> prefix, Span<byte> utf8)
    {
        if (Ascii.FromUtf16(prefix, utf8, out var bytesWritten) != OperationStatus.Done)
        {
            ThrowHelper.ThrowArgumentException(nameof(prefix), $"Invalid {nameof(Identifier)} prefix.");
        }

        return utf8[..bytesWritten];
    }

    /// <summary>
    /// Creates a new <see cref="Identifier"/> with the given prefix and a random value of the specified length.
    /// </summary>
    /// <param name="idLength">The number of random characters, excluding the prefix and its delimiter.</param>
    /// <param name="utf8Prefix">The prefix to use.</param>
    /// <returns>A new <see cref="Identifier"/> with the given prefix and a random value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="idLength"/> is outside the range <see cref="MinIdLength"/>
    /// through <see cref="MaxIdLength"/>.</exception>
    /// <exception cref="ArgumentException">The prefix is not empty and is not valid.</exception>
    public static Identifier New(int idLength, ReadOnlySpan<byte> utf8Prefix)
    {
        Guard.IsBetweenOrEqualTo(idLength, MinIdLength, MaxIdLength);

        return Create(idLength, utf8Prefix, nameof(utf8Prefix));
    }

    // The length is checked by the public overload. Only the final AsciiString needs its own array.
    private static Identifier Create(int idLength, ReadOnlySpan<byte> prefix, string prefixName, Guid? uuid = null)
    {
        Span<byte> buffer = stackalloc byte[MaxLength];
        var start = 0;
        if (!prefix.IsEmpty)
        {
            if (!prefix.TryCopyTo(buffer[..MaxPrefixLength]) || !IsValidPrefix(buffer[..prefix.Length]))
            {
                ThrowHelper.ThrowArgumentException(prefixName, $"Invalid {nameof(Identifier)} prefix.");
            }

            buffer[prefix.Length] = (byte)PrefixDelimiter;
            start = prefix.Length + 1;
        }

        var id = buffer.Slice(start, idLength);
        if (uuid is { } value)
        {
            WriteUuid(value, id);
        }
        else
        {
            RandomNumberGenerator.GetItems(ValidIdBytes, id);
        }

        return new(AsciiString.Parse(buffer[..(start + idLength)], CultureInfo.InvariantCulture), skipValidation: true);
    }

    /// <summary>
    /// The length of the identifier body produced by the <see cref="FromUuid(Guid)"/> overloads,
    /// excluding any prefix: 22 base-62 characters encode a full 128-bit value.
    /// </summary>
    public const int UuidIdLength = 22;

    /// <summary>
    /// Creates an <see cref="Identifier"/> that deterministically encodes the supplied 128-bit value.
    /// </summary>
    /// <param name="value">The value to encode. Every 128-bit value is accepted, whatever its RFC 9562 version and
    /// variant.</param>
    /// <returns>An <see cref="Identifier"/> with a fixed-length body of <see cref="UuidIdLength"/>
    /// base-62 characters, most-significant digit first, zero-padded with leading <c>'0'</c>s.
    /// The same <paramref name="value"/> always produces the same <see cref="Identifier"/>.</returns>
    public static Identifier FromUuid(Guid value)
    {
        return FromUuid(ReadOnlySpan<byte>.Empty, value);
    }

    /// <summary>
    /// Creates an <see cref="Identifier"/> with the given prefix that deterministically encodes
    /// the supplied 128-bit value.
    /// </summary>
    /// <param name="prefix">The prefix to use.</param>
    /// <param name="value">The value to encode. Every 128-bit value is accepted, whatever its RFC 9562 version and
    /// variant.</param>
    /// <returns>An <see cref="Identifier"/> with a fixed-length body of <see cref="UuidIdLength"/>
    /// base-62 characters, most-significant digit first, zero-padded with leading <c>'0'</c>s.
    /// The same <paramref name="prefix"/> and <paramref name="value"/> always produce the same
    /// <see cref="Identifier"/>.</returns>
    /// <exception cref="ArgumentException">The prefix is not empty and is not valid.</exception>
    public static Identifier FromUuid(ReadOnlySpan<char> prefix, Guid value)
    {
        Span<byte> utf8 = stackalloc byte[MaxPrefixLength];
        return Create(UuidIdLength, EncodePrefix(prefix, utf8), nameof(prefix), value);
    }

    /// <summary>
    /// Creates an <see cref="Identifier"/> with the given prefix that deterministically encodes
    /// the supplied 128-bit value.
    /// </summary>
    /// <param name="utf8Prefix">The prefix to use.</param>
    /// <param name="value">The value to encode. Every 128-bit value is accepted, whatever its RFC 9562 version and
    /// variant.</param>
    /// <returns>An <see cref="Identifier"/> with a fixed-length body of <see cref="UuidIdLength"/>
    /// base-62 characters, most-significant digit first, zero-padded with leading <c>'0'</c>s.
    /// The same <paramref name="utf8Prefix"/> and <paramref name="value"/> always produce the same
    /// <see cref="Identifier"/>.</returns>
    /// <exception cref="ArgumentException">The prefix is not empty and is not valid.</exception>
    public static Identifier FromUuid(ReadOnlySpan<byte> utf8Prefix, Guid value)
    {
        return Create(UuidIdLength, utf8Prefix, nameof(utf8Prefix), value);
    }

    private static void WriteUuid(Guid value, Span<byte> id)
    {
        Debug.Assert(ValidIdBytes.Length == ValidIdByteCount && id.Length == UuidIdLength);

        Span<byte> bytes = stackalloc byte[16];
        var written = value.TryWriteBytes(bytes, bigEndian: true, out _);
        Debug.Assert(written);

        // Use the byte order of the printed UUID on every platform.
        var remaining = BinaryPrimitives.ReadUInt128BigEndian(bytes);

        for (var i = UuidIdLength - 1; i >= 0; i--)
        {
            id[i] = ValidIdBytes[(int)(remaining % (uint)ValidIdByteCount)];
            remaining /= (uint)ValidIdByteCount;
        }

        // 62^22 > 2^128, so 22 digits always suffice.
        Debug.Assert(remaining == 0);
    }

    /// <summary>
    /// Determines whether this <see cref="Identifier"/> starts with the given sequence of characters.
    /// </summary>
    /// <param name="value">The characters to compare.</param>
    /// <returns>True if the <see cref="Identifier"/> starts with the given sequence of characters; otherwise, false.</returns>
    public bool StartsWith(ReadOnlySpan<char> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this <see cref="Identifier"/> starts with the given sequence of bytes.
    /// </summary>
    /// <param name="value">The bytes to compare.</param>
    /// <returns>True if the <see cref="Identifier"/> starts with the given sequence of bytes; otherwise, false.</returns>
    public bool StartsWith(ReadOnlySpan<byte> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this <see cref="Identifier"/> ends with the given sequence of characters.
    /// </summary>
    /// <param name="value">The characters to compare.</param>
    /// <returns>True if the <see cref="Identifier"/> ends with the given sequence of characters; otherwise, false.</returns>
    public bool EndsWith(ReadOnlySpan<char> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this <see cref="Identifier"/> ends with the given sequence of bytes.
    /// </summary>
    /// <param name="value">The bytes to compare.</param>
    /// <returns>True if the <see cref="Identifier"/> ends with the given sequence of bytes; otherwise, false.</returns>
    public bool EndsWith(ReadOnlySpan<byte> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this Identifier is equal to <paramref name="other"/> by comparing bytes.
    /// </summary>
    public bool Equals(ReadOnlySpan<byte> other)
    {
        return _value.Equals(ValuesMarshal.AsAsciiChars(other));
    }

    /// <summary>
    /// Determines whether this Identifier is equal to <paramref name="other"/> by comparing chars.
    /// </summary>
    public bool Equals(ReadOnlySpan<char> other)
    {
        return _value.Equals(other);
    }

    /// <inheritdoc/>
    public bool Equals(string? other)
    {
        return other is not null && Equals(other.AsSpan());
    }

    /// <summary>
    /// Returns a read-only span over the underlying ASCII bytes of the identifier.
    /// </summary>
    public ReadOnlySpan<byte> AsBytes()
    {
        return _value.AsBytes();
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(_value);
    }
}
