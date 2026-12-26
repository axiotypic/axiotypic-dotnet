// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic;

/// <summary>
/// An immutable sequence of two UTF-16 code units.
/// </summary>
/// <remarks>Case conversion treats a surrogate pair as one character.</remarks>
[JsonConverter(typeof(JsonStringCharNConverter<Char2>))]
public readonly struct Char2
    : IEquatable<Char2>,
      ISpanFormattable,
      ISpanParsable<Char2>,
      ISpanFormattableCharCountProvider,
      ISpanSerializable<Char2>,
      IRepeatableHash64
{
    private const int CharCount = 2;

    /// <summary>Gets the maximum number of characters used by the serialized form of a <see cref="Char2"/>.</summary>
    public static int MaxSerializedCharLength => CharCount;

    private readonly InlineArray2<char> _chars;

    /// <summary>Initializes a new <see cref="Char2"/> from two characters.</summary>
    public Char2(char c0, char c1)
    {
        _chars[0] = c0;
        _chars[1] = c1;
    }

    /// <summary>Initializes a new <see cref="Char2"/> from a tuple of two characters.</summary>
    public Char2((char c0, char c1) value) : this(value.c0, value.c1)
    {
    }

    /// <summary>Initializes a new <see cref="Char2"/> from a span of exactly two characters.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="span"/> is not exactly 2 elements long.</exception>
    public Char2(ReadOnlySpan<char> span)
    {
        if (span.Length != CharCount)
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(span));
        }

        span.CopyTo(_chars);
    }

    /// <summary>Deconstructs the value into its two component <see cref="char"/> values.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Deconstruct(out char c0, out char c1)
    {
        c0 = _chars[0];
        c1 = _chars[1];
    }

    /// <inheritdoc/>
    public bool Equals(Char2 other)
    {
        return _chars[0] == other._chars[0] && _chars[1] == other._chars[1];
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is Char2 other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(_chars[0], _chars[1]);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <inheritdoc/>
    public int GetCharCount(ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        return CharCount;
    }

    /// <inheritdoc/>
    public int GetCharCount(string? format, IFormatProvider? formatProvider)
    {
        return CharCount;
    }

    /// <summary>Creates a <see cref="Char2"/> from a two-character string.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="value"/> is not exactly 2 characters long.</exception>
    public static Char2 FromString(string value)
    {
        return TryParse(value, null, out var result)
            ? result
            : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Creates a <see cref="Char2"/> from a span of exactly two characters.</summary>
    public static Char2 FromSpan(ReadOnlySpan<char> span)
    {
        return new(span);
    }

    /// <summary>Determines whether two <see cref="Char2"/> values are equal.</summary>
    public static bool operator ==(Char2 left, Char2 right)
    {
        return left.Equals(right);
    }

    /// <summary>Determines whether two <see cref="Char2"/> values are not equal.</summary>
    public static bool operator !=(Char2 left, Char2 right)
    {
        return !left.Equals(right);
    }

    /// <summary>Returns the two-character string representation of the value.</summary>
    public static implicit operator string(Char2 value)
    {
        return value.ToString();
    }

    /// <summary>Parses a two-character string into a <see cref="Char2"/>.</summary>
    public static explicit operator Char2(string value)
    {
        return FromString(value);
    }

    /// <summary>Converts the text to uppercase using the current culture.</summary>
    public Char2 ToUpper()
    {
        return ToUpper(CultureInfo.CurrentCulture);
    }

    /// <summary>Converts the text to uppercase using the specified culture.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="cultureInfo"/> is null.</exception>
    public Char2 ToUpper(CultureInfo cultureInfo)
    {
        ArgumentNullException.ThrowIfNull(cultureInfo);
        Span<char> result = stackalloc char[CharCount];
        var written = AsSpan().ToUpper(result, cultureInfo);
        return new(result[..written]);
    }

    /// <summary>Converts the text to uppercase using the invariant culture.</summary>
    public Char2 ToUpperInvariant()
    {
        return ToUpper(CultureInfo.InvariantCulture);
    }

    /// <summary>Converts the text to lowercase using the current culture.</summary>
    public Char2 ToLower()
    {
        return ToLower(CultureInfo.CurrentCulture);
    }

    /// <summary>Converts the text to lowercase using the specified culture.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="cultureInfo"/> is null.</exception>
    public Char2 ToLower(CultureInfo cultureInfo)
    {
        ArgumentNullException.ThrowIfNull(cultureInfo);
        Span<char> result = stackalloc char[CharCount];
        var written = AsSpan().ToLower(result, cultureInfo);
        return new(result[..written]);
    }

    /// <summary>Converts the text to lowercase using the invariant culture.</summary>
    public Char2 ToLowerInvariant()
    {
        return ToLower(CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    /// <remarks>Copies the characters unchanged, ignoring the format and provider.</remarks>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (destination.Length >= CharCount)
        {
            destination[0] = _chars[0];
            destination[1] = _chars[1];
            charsWritten = CharCount;
            return true;
        }

        charsWritten = 0;
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>Returns the characters unchanged, ignoring the format and provider.</remarks>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return string.Create(CharCount, this, (span, value) =>
        {
            span[0] = value._chars[0];
            span[1] = value._chars[1];
        });
    }

    /// <inheritdoc/>
    public static Char2 Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Invalid {nameof(Char2)} value.");
        return default; // unreachable
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out Char2 result)
    {
        if (s.Length == CharCount)
        {
            result = new(s);
            return true;
        }

        result = default;
        return false;
    }

    /// <inheritdoc/>
    public static Char2 Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out Char2 result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    [UnscopedRef]
    internal ReadOnlySpan<char> AsSpan()
    {
        return _chars;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(AsSpan());
    }
}
