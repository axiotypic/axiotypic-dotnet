// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// A tag of 2 to 120 ASCII letters, digits, '-', '/', ':', '(' or ')', with a letter or digit at each end.
/// </summary>
/// <remarks>
/// In a <see href="https://datatracker.ietf.org/doc/html/rfc3986#section-3.3">URI path</see>,
/// each '/' in a tag separates segments. Escape the tag to use it as a single segment.
/// </remarks>
[ComparableValue]
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<Tag, AsciiString>))]
public readonly partial struct Tag
    : IComparableValue<Tag, AsciiString>,
      IUtf8SpanSerializable<Tag>,
      IRepeatableHash64
{
    /// <summary>
    /// The minimum length, in characters, of a <see cref="Tag"/>.
    /// </summary>
    public const int MinLength = 2;

    /// <summary>
    /// The maximum length, in characters, of a <see cref="Tag"/>.
    /// </summary>
    public const int MaxLength = 120;

    /// <summary>
    /// Gets the maximum number of characters required when serializing a <see cref="Tag"/> as text.
    /// </summary>
    public static int MaxSerializedCharLength => MaxLength;

    /// <summary>
    /// Gets the maximum number of bytes required when serializing a <see cref="Tag"/> as UTF-8.
    /// </summary>
    public static int MaxSerializedByteLength => MaxLength;

    /// <summary>
    /// An empty <see cref="Tag"/>, which is the default value.
    /// </summary>
    /// <remarks>
    /// Empty text is not a valid <see cref="Tag"/>. The JSON and EF Core converters refuse to write this value, because
    /// they could not read it back. Use a nullable property for an optional tag.
    /// </remarks>
    public static readonly Tag Empty;

    /// <summary>
    /// Gets a value indicating whether this is a tag, rather than <see cref="Empty"/>.
    /// </summary>
    public bool IsInitialized => !_value.IsEmpty;

    /// <summary>
    /// Initializes a new <see cref="Tag"/> from the supplied string, validating its contents.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="tag"/> is not a valid <see cref="Tag"/>.
    /// </exception>
    public Tag(string tag) : this(tag is not null ? tag.AsSpan() : throw new ArgumentNullException(nameof(tag)))
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Tag"/> from the supplied character span, validating its contents.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="tag"/> is not a valid <see cref="Tag"/>.
    /// </exception>
    public Tag(ReadOnlySpan<char> tag)
    {
        if (!TryParse(tag, out var result))
        {
            throw new ArgumentOutOfRangeException(nameof(tag), $"Invalid {nameof(Tag)} value.");
        }

        this = result;
    }

    /// <summary>
    /// Parses a span of characters into a <see cref="Tag"/> using the default format provider.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="s"/> is not a valid <see cref="Tag"/>.</exception>
    public static Tag Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static Tag Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<Tag>($"Invalid {nameof(Tag)} value.");
    }

    /// <summary>
    /// Parses a span of characters into a <see cref="Tag"/> using the invariant culture.
    /// </summary>
    public static Tag ParseInvariant(ReadOnlySpan<char> s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Tag result)
    {
        if (!IsValidTag(s) || !AsciiString.TryParse(s, provider, out var value))
        {
            result = default;
            return false;
        }

        result = new Tag(value, true);
        return true;
    }

    /// <summary>
    /// Attempts to parse a span of characters into a <see cref="Tag"/> using the default format provider.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> s, out Tag result)
    {
        return TryParse(s, default, out result);
    }

    /// <summary>
    /// Attempts to parse a span of characters into a <see cref="Tag"/> using the invariant culture.
    /// </summary>
    public static bool TryParseInvariant(ReadOnlySpan<char> s, out Tag result)
    {
        return TryParse(s, CultureInfo.InvariantCulture, out result);
    }

    /// <inheritdoc/>
    public static Tag Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
    {
        if (TryParse(utf8Text, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<Tag>($"Cannot parse UTF-8 input as {nameof(Tag)}.");
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out Tag result)
    {
        if (!IsValidBytes(utf8Text) || !AsciiString.TryParse(utf8Text, provider, out var value))
        {
            result = default;
            return false;
        }

        result = new Tag(value, skipValidation: true);
        return true;
    }

    private const string ValidChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-:/()";
    private static readonly SearchValues<char> s_validChars = SearchValues.Create(ValidChars);
    private static readonly SearchValues<byte> s_validBytes = SearchValues.Create(Encoding.ASCII.GetBytes(ValidChars));

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="Tag"/>:
    /// between <see cref="MinLength"/> and <see cref="MaxLength"/> characters, beginning and ending with
    /// an ASCII letter or digit, and containing only letters, digits, '-', '/', ':', '(' or ')'.
    /// </summary>
    public static bool IsValidValue(AsciiString value)
    {
        return IsValidBytes(value.AsBytes());
    }

    private static bool IsValidBytes(ReadOnlySpan<byte> value)
    {
        return value.Length is >= MinLength and <= MaxLength
            && char.IsAsciiLetterOrDigit((char)value[0])
            && char.IsAsciiLetterOrDigit((char)value[^1])
            && !value.ContainsAnyExcept(s_validBytes);
    }

    /// <summary>
    /// Returns a <see cref="string"/> equal to <paramref name="chars"/>.
    /// </summary>
    public static string GetString(ReadOnlySpan<char> chars)
    {
        return chars.ToString();
    }

    /// <summary>
    /// Returns <see langword="true"/> if the supplied character span is a valid <see cref="Tag"/>.
    /// </summary>
    public static bool IsValidTag(ReadOnlySpan<char> tag)
    {
        return tag.Length is >= MinLength and <= MaxLength
            && char.IsAsciiLetterOrDigit(tag[0])
            && char.IsAsciiLetterOrDigit(tag[^1])
            && !tag.ContainsAnyExcept(s_validChars);
    }

    /// <summary>
    /// Returns the underlying value as an <see cref="AsciiString"/>.
    /// </summary>
    public AsciiString AsAsciiString()
    {
        return _value;
    }

    /// <summary>
    /// Returns a read-only span over the underlying ASCII bytes.
    /// </summary>
    public ReadOnlySpan<byte> AsBytes()
    {
        return _value.AsBytes();
    }

    /// <summary>
    /// Returns a read-only span over the underlying ASCII characters.
    /// </summary>
    public ReadOnlySpan<AsciiChar> AsAsciiChars()
    {
        return _value.AsSpan();
    }

    /// <summary>
    /// Determines whether this tag begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(AsciiString value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this tag begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(ReadOnlySpan<AsciiChar> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this tag begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(ReadOnlySpan<byte> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this tag begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(ReadOnlySpan<char> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this tag ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(AsciiString value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this tag ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(ReadOnlySpan<AsciiChar> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this tag ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(ReadOnlySpan<byte> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this tag ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(ReadOnlySpan<char> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this tag contains <paramref name="value"/>.
    /// </summary>
    public bool Contains(AsciiString value)
    {
        return _value.Contains(value);
    }

    /// <summary>
    /// Determines whether this tag contains <paramref name="value"/>.
    /// </summary>
    public bool Contains(ReadOnlySpan<AsciiChar> value)
    {
        return _value.Contains(value);
    }

    /// <summary>
    /// Determines whether this tag contains <paramref name="value"/>.
    /// </summary>
    public bool Contains(ReadOnlySpan<byte> value)
    {
        return _value.Contains(value);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(_value);
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Explicitly converts a string to a <see cref="Tag"/>.
    /// </summary>
    public static explicit operator Tag(string tag)
    {
        return new(tag);
    }

#pragma warning restore CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Explicitly converts a <see cref="Tag"/> to its string representation.
    /// </summary>
    public static explicit operator string(Tag tag)
    {
        return tag.ToString();
    }
}
