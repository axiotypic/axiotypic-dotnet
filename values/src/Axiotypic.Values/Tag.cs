// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Runtime.InteropServices;
using Axiotypic.Values.Text.Json.Serialization;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Values;

/// <summary>
/// A tag containing ASCII letters, digits, '-', '/', ':', '(' or ')', with a letter or digit
/// at each end. A '/' in the value separates URI path segments.
/// </summary>
/// <remarks>
///     See: <see href="https://www.ietf.org/rfc/rfc3986.html">RFC 3986: Uniform Resource
///     Identifier (URI): Generic Syntax</see>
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
    /// An empty <see cref="Tag"/>.
    /// </summary>
    public static readonly Tag Empty;

    /// <summary>
    /// Initialises a new <see cref="Tag"/> from the supplied string, validating its contents.
    /// </summary>
    public Tag(string tag) : this(tag is not null ? tag.AsSpan() : throw new ArgumentNullException(nameof(tag)), false)
    {
    }

    /// <summary>
    /// Initialises a new <see cref="Tag"/> from the supplied character span, validating its contents.
    /// </summary>
    public Tag(ReadOnlySpan<char> tag) : this(tag, false)
    {
    }

    private Tag(ReadOnlySpan<char> tag, bool skipValidation)
    {
        if (!skipValidation && !IsValidTag(tag))
        {
            throw new ArgumentOutOfRangeException(
                nameof(tag),
                tag.Length > MaxLength ? tag[..MaxLength].ToString() : tag.ToString(),
                $"'{(tag.Length > 64 ? tag[..64] : tag)}' is not a valid {nameof(Tag)} value");
        }

        if (!AsciiString.TryParse(tag, out var value))
        {
            throw new ArgumentOutOfRangeException(
                nameof(tag),
                tag.Length > MaxLength ? tag[..MaxLength].ToString() : tag.ToString(),
                $"'{(tag.Length > 64 ? tag[..64] : tag)}' is not a valid {nameof(Tag)} value");
        }

        _value = value;
    }

    /// <inheritdoc/>
    public static Tag Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<Tag>($"Cannot parse '{(s.Length > 64 ? s[..64] : s)}' as {nameof(Tag)}.");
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
        if (utf8Text.Length is < MinLength or > MaxLength || !System.Text.Ascii.IsValid(utf8Text))
        {
            result = default;
            return false;
        }

        return ValueParser.TryParse<Tag, AsciiString>(utf8Text, provider, out result);
    }

    private static readonly FrozenSet<char> s_nonLetterDigitChars = ['-', ':', '/', '(', ')'];

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="Tag"/>:
    /// between <see cref="MinLength"/> and <see cref="MaxLength"/> characters, beginning and ending with
    /// an ASCII letter or digit, and containing only letters, digits, '-', '/', ':', '(' or ')'.
    /// </summary>
    public static bool IsValidValue(AsciiString value)
    {
        if (value.Length is < MinLength or > MaxLength)
        {
            return false;
        }

        if (!AsciiChar.IsLetterOrDigit(value[0]) || !AsciiChar.IsLetterOrDigit(value[^1]))
        {
            return false;
        }

        for (var i = 1; i < value.Length - 1; i++)
        {
            var c = value[i];

            if (AsciiChar.IsLetterOrDigit(c) || s_nonLetterDigitChars.Contains(c))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    /// <summary>
    /// Returns a pooled <see cref="string"/> instance equal to <paramref name="chars"/>.
    /// </summary>
    public static string GetString(ReadOnlySpan<char> chars)
    {
        return TagStringPool.Shared.GetOrAdd(chars);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the supplied character span is a valid <see cref="Tag"/>.
    /// </summary>
    public static bool IsValidTag(ReadOnlySpan<char> tag)
    {
        return tag.Length is >= MinLength and <= MaxLength
            && char.IsAsciiLetterOrDigit(tag[0])
            && char.IsAsciiLetterOrDigit(tag[^1])
            && tag.All((char c) => char.IsAsciiLetterOrDigit(c) || s_nonLetterDigitChars.Contains(c));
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
        return ValuesMarshal.AsBytes(_value.AsSpan());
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

    private static class TagStringPool
    {
        public static readonly StringPool Shared = new();
    }
}
