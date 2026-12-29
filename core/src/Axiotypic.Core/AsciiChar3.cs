// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic;

/// <summary>
/// An immutable sequence of three ASCII bytes.
/// </summary>
[JsonConverter(typeof(JsonStringAsciiCharNConverter<AsciiChar3>))]
public readonly struct AsciiChar3
    : IComparable<AsciiChar3>,
      IEquatable<AsciiChar3>,
      IEqualityOperators<AsciiChar3, AsciiChar3, bool>,
      ISpanFormattable,
      ISpanParsable<AsciiChar3>,
      IConvertibleTo<AsciiChar3, string>,
      ITryConvertibleFrom<AsciiChar3, string>,
      IUtf8SpanSerializable<AsciiChar3>,
      ISpanFormattableCharCountProvider,
      IRepeatableHash64
{
    private const int CharCount = 3;

    /// <summary>Gets the number of bytes used by the UTF-8 serialized form of an <see cref="AsciiChar3"/>.</summary>
    public static int MaxSerializedByteLength => 3;

    private readonly InlineArray3<AsciiChar> _chars;

    /// <summary>Initializes a new <see cref="AsciiChar3"/> from three ASCII characters.</summary>
    public AsciiChar3(AsciiChar c0, AsciiChar c1, AsciiChar c2)
    {
        _chars[0] = c0;
        _chars[1] = c1;
        _chars[2] = c2;
    }

    /// <summary>Initializes a new <see cref="AsciiChar3"/> from three characters in the ASCII range.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if any value is not an ASCII character.</exception>
    public AsciiChar3(char c0, char c1, char c2)
        : this(new AsciiChar(c0, nameof(c0)), new AsciiChar(c1, nameof(c1)), new AsciiChar(c2, nameof(c2)))
    {
    }

    /// <summary>Initializes a new <see cref="AsciiChar3"/> from a tuple of three ASCII characters.</summary>
    public AsciiChar3((AsciiChar c0, AsciiChar c1, AsciiChar c2) value) : this(value.c0, value.c1, value.c2)
    {
    }

    /// <summary>Initializes a new <see cref="AsciiChar3"/> from a tuple of three characters in the ASCII range.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if any value is not an ASCII character.</exception>
    public AsciiChar3((char c0, char c1, char c2) value)
        : this(new AsciiChar(value.c0, nameof(value)), new AsciiChar(value.c1, nameof(value)), new AsciiChar(value.c2, nameof(value)))
    {
    }

    /// <summary>Initializes a new <see cref="AsciiChar3"/> from a span of exactly three ASCII characters.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="span"/> is not exactly 3 elements long.</exception>
    public AsciiChar3(ReadOnlySpan<AsciiChar> span)
    {
        if (span.Length != CharCount)
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(span));
        }

        span.CopyTo(_chars);
    }

    /// <summary>Initializes a new <see cref="AsciiChar3"/> from a span of exactly three characters in the ASCII range.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="span"/> is not exactly 3 elements or contains non-ASCII characters.</exception>
    public AsciiChar3(ReadOnlySpan<char> span)
    {
        if (span.Length != CharCount)
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(span));
        }

        this = new(new AsciiChar(span[0], nameof(span)), new AsciiChar(span[1], nameof(span)), new AsciiChar(span[2], nameof(span)));
    }

    /// <summary>Deconstructs the value into its three component <see cref="AsciiChar"/> values.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Deconstruct(out AsciiChar c0, out AsciiChar c1, out AsciiChar c2)
    {
        c0 = _chars[0];
        c1 = _chars[1];
        c2 = _chars[2];
    }

    /// <inheritdoc/>
    public bool Equals(AsciiChar3 other)
    {
        return _chars[0] == other._chars[0] && _chars[1] == other._chars[1] && _chars[2] == other._chars[2];
    }

    /// <summary>Determines whether the value equals the specified string (compared as ASCII).</summary>
    public bool Equals(string? other)
    {
        return other is not null && Equals(other.AsSpan());
    }

    /// <summary>Determines whether the value equals the specified string ignoring ASCII case.</summary>
    public bool EqualsIgnoreCase(string? other)
    {
        return other is not null && EqualsIgnoreCase(other.AsSpan());
    }

    /// <summary>Determines whether the value equals the specified character memory.</summary>
    public bool Equals(ReadOnlyMemory<char> other)
    {
        return Equals(other.Span);
    }

    /// <summary>Determines whether the value equals the specified character span.</summary>
    public bool Equals(ReadOnlySpan<char> other)
    {
        return other.Length == CharCount && other[0] == _chars[0] && other[1] == _chars[1] && other[2] == _chars[2];
    }

    /// <summary>Determines whether the value equals the specified character span ignoring ASCII case.</summary>
    public bool EqualsIgnoreCase(ReadOnlySpan<char> other)
    {
        return other.Length == CharCount
            && Ascii.EqualsIgnoreCase([_chars[0].ToChar(), _chars[1].ToChar(), _chars[2].ToChar()], other);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is AsciiChar3 other && Equals(other);
    }

    /// <summary>Determines whether two <see cref="AsciiChar3"/> values are equal ignoring ASCII case.</summary>
    public bool EqualsIgnoreCase(AsciiChar3 other)
    {
        return AsciiChar.EqualsIgnoreCase(_chars[0], other._chars[0])
               && AsciiChar.EqualsIgnoreCase(_chars[1], other._chars[1])
               && AsciiChar.EqualsIgnoreCase(_chars[2], other._chars[2]);
    }

    /// <summary>Compares this instance to another <see cref="AsciiChar3"/> ignoring ASCII case.</summary>
    /// <inheritdoc cref="AsciiChar3Comparer.IgnoreCase" path="/remarks"/>
    public int CompareToIgnoreCase(AsciiChar3 other)
    {
        var c = AsciiChar.CompareToIgnoreCase(_chars[0], other._chars[0]);

        if (c != 0)
        {
            return c;
        }

        c = AsciiChar.CompareToIgnoreCase(_chars[1], other._chars[1]);

        return c != 0 ? c : AsciiChar.CompareToIgnoreCase(_chars[2], other._chars[2]);
    }

    /// <inheritdoc/>
    public int CompareTo(AsciiChar3 other)
    {
        var c = _chars[0].CompareTo(other._chars[0]);

        if (c != 0)
        {
            return c;
        }

        c = _chars[1].CompareTo(other._chars[1]);

        return c != 0 ? c : _chars[2].CompareTo(other._chars[2]);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        // One hash of the three characters takes less time than a hash of each.
        return HashCode.Combine((_chars[0].ToByte() << 16) | (_chars[1].ToByte() << 8) | _chars[2].ToByte());
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <inheritdoc/>
    public int GetCharCount(ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        return MaxSerializedByteLength;
    }

    /// <inheritdoc/>
    public int GetCharCount(string? format, IFormatProvider? formatProvider)
    {
        return MaxSerializedByteLength;
    }

    /// <summary>Converts this value to a <see cref="Char3"/>.</summary>
    public Char3 ToChar3()
    {
        return new((char)_chars[0], (char)_chars[1], (char)_chars[2]);
    }

    /// <summary>Returns a new array containing the three characters as UTF-16 <see cref="char"/> values.</summary>
    public char[] ToCharArray()
    {
        return [_chars[0], _chars[1], _chars[2]];
    }

    /// <summary>Creates an <see cref="AsciiChar3"/> from a three-character string.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="value"/> is not exactly 3 ASCII characters.</exception>
    public static AsciiChar3 FromString(string value)
    {
        return TryParse(value, null, out var result)
            ? result
            : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Creates an <see cref="AsciiChar3"/> from a span of exactly three ASCII characters.</summary>
    public static AsciiChar3 FromSpan(ReadOnlySpan<AsciiChar> span)
    {
        return new(span);
    }

    /// <summary>Determines whether two <see cref="AsciiChar3"/> values are equal.</summary>
    public static bool operator ==(AsciiChar3 left, AsciiChar3 right)
    {
        return left.Equals(right);
    }

    /// <summary>Determines whether two <see cref="AsciiChar3"/> values are not equal.</summary>
    public static bool operator !=(AsciiChar3 left, AsciiChar3 right)
    {
        return !left.Equals(right);
    }

    /// <summary>Returns the three-character string representation of the value.</summary>
    public static implicit operator string(AsciiChar3 value)
    {
        return value.ToString();
    }

    /// <summary>Converts an <see cref="AsciiChar3"/> to a <see cref="Char3"/>.</summary>
    public static implicit operator Char3(AsciiChar3 value)
    {
        return value.ToChar3();
    }

    /// <summary>Parses a three-character string into an <see cref="AsciiChar3"/>.</summary>
    public static explicit operator AsciiChar3(string value)
    {
        return FromString(value);
    }

    /// <summary>Returns a new value with all three characters uppercased. Non-letters are unchanged.</summary>
    public AsciiChar3 ToUpper()
    {
        return new(_chars[0].ToUpper(), _chars[1].ToUpper(), _chars[2].ToUpper());
    }

    /// <summary>Returns a new value with all three characters lowercased. Non-letters are unchanged.</summary>
    public AsciiChar3 ToLower()
    {
        return new(_chars[0].ToLower(), _chars[1].ToLower(), _chars[2].ToLower());
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Use an empty format, <c>G</c> or <c>g</c> for the value unchanged, <c>L</c> or <c>l</c> for lowercase, or
    /// <c>U</c> or <c>u</c> for uppercase.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        var casing = AsciiChar.ParseFormat(format);

        if (destination.Length >= CharCount)
        {
            destination[0] = (char)_chars[0].Format(casing);
            destination[1] = (char)_chars[1].Format(casing);
            destination[2] = (char)_chars[2].Format(casing);
            charsWritten = CharCount;
            return true;
        }

        charsWritten = 0;
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Use an empty format, <c>G</c> or <c>g</c> for the value unchanged, <c>L</c> or <c>l</c> for lowercase, or
    /// <c>U</c> or <c>u</c> for uppercase.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return string.Create(CharCount, (this, format, formatProvider), (span, state) =>
        {
            var (value, format, formatProvider) = state;
            _ = value.TryFormat(span, out _, format, formatProvider);
        });
    }

    /// <summary>Returns the string representation with all letters lowercased.</summary>
    public string ToStringLower()
    {
        return ToString("L", null);
    }

    /// <summary>Returns the string representation with all letters uppercased.</summary>
    public string ToStringUpper()
    {
        return ToString("U", null);
    }

    /// <inheritdoc/>
    public static AsciiChar3 Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Invalid {nameof(AsciiChar3)} value.");
        return default; // unreachable
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out AsciiChar3 result)
    {
        if (s.Length == CharCount && AsciiChar.IsAscii(s[0])
                                  && AsciiChar.IsAscii(s[1]) && AsciiChar.IsAscii(s[2]))
        {
            result = new(s);
            return true;
        }

        result = default;
        return false;
    }

    /// <inheritdoc/>
    public static AsciiChar3 Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out AsciiChar3 result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    static string IConvertibleTo<AsciiChar3, string>.ConvertTo(AsciiChar3 value)
    {
        return value.ToString();
    }

    static bool ITryConvertibleFrom<AsciiChar3, string>.TryFromValue(string value, out AsciiChar3 result)
    {
        return TryParse(value, null, out result);
    }

    /// <inheritdoc/>
    public static AsciiChar3 Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
    {
        if (TryParse(utf8Text, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Invalid {nameof(AsciiChar3)} value.");
        return default; // unreachable
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<byte> utf8Text,
        IFormatProvider? provider,
        out AsciiChar3 result)
    {
        if (utf8Text.Length != CharCount
            || !AsciiChar.IsAscii(utf8Text[0])
            || !AsciiChar.IsAscii(utf8Text[1])
            || !AsciiChar.IsAscii(utf8Text[2]))
        {
            result = default;
            return false;
        }

        result = new((AsciiChar)utf8Text[0], (AsciiChar)utf8Text[1], (AsciiChar)utf8Text[2]);
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Use an empty format, <c>G</c> or <c>g</c> for the value unchanged, <c>L</c> or <c>l</c> for lowercase, or
    /// <c>U</c> or <c>u</c> for uppercase.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public bool TryFormat(
        Span<byte> utf8Destination,
        out int bytesWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        var casing = AsciiChar.ParseFormat(format);

        if (utf8Destination.Length >= CharCount)
        {
            utf8Destination[0] = _chars[0].Format(casing);
            utf8Destination[1] = _chars[1].Format(casing);
            utf8Destination[2] = _chars[2].Format(casing);
            bytesWritten = CharCount;
            return true;
        }

        bytesWritten = 0;
        return false;
    }

    [UnscopedRef]
    internal ReadOnlySpan<AsciiChar> AsSpan()
    {
        return _chars;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(AsSpan());
    }

    /// <summary>Determines whether one <see cref="AsciiChar3"/> precedes another.</summary>
    public static bool operator <(AsciiChar3 left, AsciiChar3 right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Determines whether one <see cref="AsciiChar3"/> precedes or equals another.</summary>
    public static bool operator <=(AsciiChar3 left, AsciiChar3 right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Determines whether one <see cref="AsciiChar3"/> follows another.</summary>
    public static bool operator >(AsciiChar3 left, AsciiChar3 right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Determines whether one <see cref="AsciiChar3"/> follows or equals another.</summary>
    public static bool operator >=(AsciiChar3 left, AsciiChar3 right)
    {
        return left.CompareTo(right) >= 0;
    }
}
