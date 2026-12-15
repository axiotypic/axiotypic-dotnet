// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values.Web;

/// <summary>
/// An immutable sequence of ASCII characters used to identify a specific version of a resource.
/// Limited to a maximum of 4096 characters.
/// </summary>
/// <remarks>
/// See <see href="https://datatracker.ietf.org/doc/html/rfc9110#section-8.8.3">RFC 9110, section 8.8.3.</see>
/// </remarks>
[ComparableValue]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<Etag, AsciiString>))]
[StructLayout(LayoutKind.Sequential)]
public readonly partial struct Etag
    : IComparableValue<Etag, AsciiString>,
      IUtf8SpanSerializable<Etag>,
      IRepeatableHash64
{
    /// <summary>
    /// The maximum number of characters required to serialize an <see cref="Etag"/>.
    /// </summary>
    public static int MaxSerializedCharLength => MaxLength;

    /// <summary>
    /// The maximum number of UTF-8 bytes required to serialize an <see cref="Etag"/>.
    /// </summary>
    public static int MaxSerializedByteLength => MaxLength;

    /// <summary>
    /// The maximum permitted length, in characters, of an <see cref="Etag"/> value.
    /// </summary>
    public const int MaxLength = 1024 * 4;

    /// <summary>
    /// Initializes a new <see cref="Etag"/> by parsing the specified string.
    /// </summary>
    public Etag(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        if (code.Length is 0 or > MaxLength)
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(code), $"'{(code.Length > 64 ? code[..64] : code)}' is not a valid {nameof(Etag)} value.");
        }

        _value = AsciiString.Parse(code, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Initializes a new <see cref="Etag"/> by parsing the specified character span.
    /// </summary>
    public Etag(ReadOnlySpan<char> code)
    {
        if (code.Length is 0 or > MaxLength)
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(code), $"'{(code.Length > 64 ? code[..64] : code)}' is not a valid {nameof(Etag)} value.");
        }

        _value = AsciiString.Parse(code, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Initializes a new <see cref="Etag"/> from the specified ASCII string.
    /// </summary>
    public Etag(AsciiString code)
        : this(code, false)
    {
    }

    /// <summary>
    /// Gets the length, in characters, of this <see cref="Etag"/>.
    /// </summary>
    public int Length => _value.Length;

    /// <summary>
    /// Returns <see langword="true"/> if the specified value is a valid <see cref="Etag"/>;
    /// that is, non-empty and no longer than <see cref="MaxLength"/> characters.
    /// </summary>
    public static bool IsValidValue(AsciiString value)
    {
        return value is { IsEmpty: false, Length: <= MaxLength };
    }

    /// <inheritdoc/>
    public static Etag Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<Etag>($"Cannot parse '{(s.Length > 64 ? s[..64] : s)}' as {nameof(Etag)}.");
    }

    /// <summary>
    /// Parses a span of characters into an <see cref="Etag"/> using the invariant culture.
    /// </summary>
    public static Etag ParseInvariant(ReadOnlySpan<char> s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Etag result)
    {
        if (s.Length is 0 or > MaxLength || !System.Text.Ascii.IsValid(s))
        {
            result = default;
            return false;
        }

        return ValueParser.TryParse<Etag, AsciiString>(s, provider, out result);
    }

    /// <summary>
    /// Attempts to parse a span of characters into an <see cref="Etag"/> using the default format provider.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> s, out Etag result)
    {
        return TryParse(s, default, out result);
    }

    /// <summary>
    /// Attempts to parse a span of characters into an <see cref="Etag"/> using the invariant culture.
    /// </summary>
    public static bool TryParseInvariant(ReadOnlySpan<char> s, out Etag result)
    {
        return TryParse(s, CultureInfo.InvariantCulture, out result);
    }

    /// <inheritdoc/>
    public static Etag Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
    {
        if (TryParse(utf8Text, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<Etag>($"Cannot parse UTF-8 input as {nameof(Etag)}.");
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out Etag result)
    {
        if (utf8Text.Length is 0 or > MaxLength || !System.Text.Ascii.IsValid(utf8Text))
        {
            result = default;
            return false;
        }

        return ValueParser.TryParse<Etag, AsciiString>(utf8Text, provider, out result);
    }

    /// <summary>
    /// Returns <see langword="true"/> if this <see cref="Etag"/> equals the specified character span.
    /// </summary>
    public bool Equals(ReadOnlySpan<char> other)
    {
        return _value.Equals(other);
    }

    /// <summary>
    /// Returns <see langword="true"/> if this <see cref="Etag"/> equals the specified character span,
    /// ignoring case.
    /// </summary>
    public bool EqualsIgnoreCase(ReadOnlySpan<char> other)
    {
        return _value.EqualsIgnoreCase(other);
    }

    /// <summary>
    /// Returns <see langword="true"/> if this <see cref="Etag"/> equals the specified string.
    /// </summary>
    public bool Equals(string other)
    {
        return _value.Equals(other);
    }

    /// <summary>
    /// Returns a read-only span over the underlying ASCII characters.
    /// </summary>
    public ReadOnlySpan<AsciiChar> AsSpan()
    {
        return _value.AsSpan();
    }

    /// <summary>
    /// Returns a new <see cref="char"/> array containing the characters of this <see cref="Etag"/>.
    /// </summary>
    public char[] ToCharArray()
    {
        return _value.ToCharArray();
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Explicitly converts a <see cref="string"/> to an <see cref="Etag"/> by parsing it
    /// using the invariant culture.
    /// </summary>
    public static explicit operator Etag(string value)
    {
        return Parse(value, CultureInfo.InvariantCulture);
    }

#pragma warning restore CA2225 // Operator overloads have named alternates

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(_value);
    }
}
