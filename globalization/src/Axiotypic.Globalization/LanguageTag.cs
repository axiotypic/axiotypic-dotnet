// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Axiotypic.Values;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Text.Json.Serialization;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Globalization;

/// <summary>
/// A language tag as defined by <see href="https://www.rfc-editor.org/rfc/rfc5646.html">RFC5646</see>.
/// </summary>
[ComparableValue]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<LanguageTag, AsciiString>))]
[StructLayout(LayoutKind.Sequential)]
public readonly partial struct LanguageTag
    : IComparableValue<LanguageTag, AsciiString>,
      IUtf8SpanSerializable<LanguageTag>,
      IRepeatableHash64
{
    /// <summary>
    /// The maximum language-tag length accepted by this implementation.
    /// </summary>
    /// <remarks>
    /// RFC 5646 requires limited buffers to support at least 35 characters. Longer tags can be valid.
    /// See <see href="https://www.rfc-editor.org/rfc/rfc5646.html#section-4.4.1"/>.
    /// </remarks>
    public const int MaxLength = 35;

    /// <inheritdoc/>
    public static int MaxSerializedCharLength => MaxLength;

    /// <inheritdoc/>
    public static int MaxSerializedByteLength => MaxLength;

    private static readonly Regex s_regex = GetValidationRegex();

    /// <summary>
    /// Returns a value indicating whether the specified value is a valid language tag.
    /// </summary>
    /// <param name="value">The value to check.</param>
    public static bool IsValidValue(AsciiString value)
    {
        return IsValidValue(value.AsBytes());
    }

    /// <summary>
    /// Gets the length of the underlying value, in characters.
    /// </summary>
    public int Length => _value.Length;

    /// <summary>
    /// Creates a <see cref="LanguageTag"/> from the name of the specified <see cref="CultureInfo"/>.
    /// The invariant culture, which has no name, gives <c>und</c> (undetermined).
    /// </summary>
    /// <param name="cultureInfo">The culture from which to take the language tag.</param>
    public static LanguageTag FromCultureInfo(CultureInfo cultureInfo)
    {
        ArgumentNullException.ThrowIfNull(cultureInfo);
        return FromString(cultureInfo.Name.Length == 0 ? "und" : cultureInfo.Name);
    }

    /// <summary>
    /// Creates a <see cref="LanguageTag"/> from the specified string.
    /// </summary>
    /// <param name="languageTag">The language tag string.</param>
    public static LanguageTag FromString(string languageTag)
    {
        ArgumentNullException.ThrowIfNull(languageTag);
        return new(AsciiString.Parse(languageTag, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Creates a <see cref="LanguageTag"/> from the specified UTF-8 byte span.
    /// </summary>
    /// <param name="languageTag">The language tag bytes.</param>
    public static LanguageTag FromByteSpan(ReadOnlySpan<byte> languageTag)
    {
        return new(AsciiString.Parse(languageTag, null));
    }

    /// <summary>
    /// Creates a <see cref="LanguageTag"/> from the specified character span.
    /// </summary>
    /// <param name="languageTag">The language tag characters.</param>
    public static LanguageTag FromCharSpan(ReadOnlySpan<char> languageTag)
    {
        return new(AsciiString.Parse(languageTag, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Returns a value indicating whether the specified value is a valid language tag.
    /// </summary>
    /// <param name="value">The value to check.</param>
    public static bool IsValidValue(ReadOnlySpan<AsciiChar> value)
    {
        if (value.Length > MaxLength)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[value.Length];
        for (var i = 0; i < value.Length; i++)
        {
            bytes[i] = value[i];
        }

        return IsValidValue(bytes);
    }

    /// <summary>
    /// Returns a value indicating whether the specified value is a valid language tag.
    /// </summary>
    /// <param name="value">The value to check, as UTF-8 bytes.</param>
    public static bool IsValidValue(ReadOnlySpan<byte> value)
    {
        switch (value.Length)
        {
            case < 2 or > MaxLength:
                return false;
            case 5 when value[2] == '-': // Most common case
                return AsciiChar.IsLetter(value[0])
                    && AsciiChar.IsLetter(value[1])
                    && AsciiChar.IsLetter(value[3])
                    && AsciiChar.IsLetter(value[4]);
            case 2: // Two-character primary language subtag only
                return AsciiChar.IsLetter(value[0])
                    && AsciiChar.IsLetter(value[1]);
            case 3 when value[1] != '-': // Leave short private-use tags such as x-a to the regex.
                return AsciiChar.IsLetter(value[0])
                    && AsciiChar.IsLetter(value[1])
                    && AsciiChar.IsLetter(value[2]);
            default:
                break;
        }

        // Fall back to regex
        Span<char> buffer = stackalloc char[MaxSerializedCharLength];

        for (var i = 0; i < value.Length; i++)
        {
            buffer[i] = (char)value[i];
        }

        try
        {
            var tag = buffer[..value.Length];
            return s_regex.IsMatch(tag) && !HasDuplicateVariantOrSingleton(tag);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    // RFC 5646 section 2.2.9 rules out repeated variants and extension singletons.
    // The grammar has already established the lengths and order of the subtags.
    private static bool HasDuplicateVariantOrSingleton(ReadOnlySpan<char> tag)
    {
        var separator = tag.IndexOf('-');
        if (separator <= 1)
        {
            // No subtags, a private-use tag starting with x-, or a grandfathered i- tag.
            return false;
        }

        var subtags = tag[(separator + 1)..];
        // Even a single-letter subtag needs a preceding hyphen.
        Span<Range> seen = stackalloc Range[MaxLength / 2];
        var count = 0;
        var inExtension = false;
        foreach (var range in subtags.Split('-'))
        {
            var subtag = subtags[range];
            if (subtag.Length == 1)
            {
                if (subtag[0] is 'x' or 'X')
                {
                    break; // Everything that follows is private use.
                }

                inExtension = true;
            }
            else if (inExtension || !IsVariant(subtag))
            {
                continue;
            }

            foreach (var previous in seen[..count])
            {
                if (subtag.Equals(subtags[previous], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            seen[count++] = range;
        }

        return false;

        static bool IsVariant(ReadOnlySpan<char> subtag)
        {
            return subtag.Length >= 5 || (subtag.Length == 4 && char.IsAsciiDigit(subtag[0]));
        }
    }

    /// <summary>
    /// Determines if the specified language tag is equal to this value. Language tag comparisons are
    /// <see href="https://datatracker.ietf.org/doc/html/rfc5646#section-2.1.1">case insensitive</see>.
    /// </summary>
    public bool Equals(LanguageTag other)
    {
        return _value.EqualsIgnoreCase(other._value);
    }

    /// <summary>
    /// Determines if the specified value is equal to this value. Language tag comparisons are
    /// <see href="https://datatracker.ietf.org/doc/html/rfc5646#section-2.1.1">case insensitive</see>.
    /// </summary>
    public bool Equals(AsciiString other)
    {
        return _value.EqualsIgnoreCase(other);
    }

    /// <summary>
    /// Determines if the specified value is equal to this value. Language tag comparisons are
    /// <see href="https://datatracker.ietf.org/doc/html/rfc5646#section-2.1.1">case insensitive</see>.
    /// </summary>
    public bool Equals(ReadOnlySpan<char> other)
    {
        return _value.EqualsIgnoreCase(other);
    }

    /// <summary>
    /// Determines if the specified value is equal to this value. Language tag comparisons are
    /// <see href="https://datatracker.ietf.org/doc/html/rfc5646#section-2.1.1">case insensitive</see>.
    /// </summary>
    public bool Equals(string other)
    {
        return _value.EqualsIgnoreCase(other);
    }

    /// <summary>
    /// Compares this language tag with another. Comparisons are
    /// <see href="https://datatracker.ietf.org/doc/html/rfc5646#section-2.1.1">case insensitive</see>.
    /// </summary>
    /// <param name="other">The language tag to compare with this instance.</param>
    public int CompareTo(LanguageTag other)
    {
        return _value.CompareToIgnoreCase(other._value);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return AsciiStringComparer.IgnoreCase.GetHashCode(_value);
    }

    // The value generator calls this method when formatting a tag.
    private static string GetString(ReadOnlySpan<char> s)
    {
        return LanguageTagStringPool.Shared.GetOrAdd(s);
    }

    /// <summary>
    /// Determines whether the language part (the primary language subtag) of this language tag
    /// matches the language part of <paramref name="otherLangPart"/>.
    /// </summary>
    /// <param name="otherLangPart">The other language tag to compare against.</param>
    public bool LanguagePartEquals(LanguageTag otherLangPart)
    {
        return LanguagePartEquals(otherLangPart.GetLanguagePartSpan());
    }

    /// <summary>
    /// Gets the <see cref="AsciiString"/> representation of this <see cref="LanguageTag"/>.
    /// </summary>
    public AsciiString AsAsciiString()
    {
        return _value;
    }

    /// <summary>
    /// Returns the language tag as an array of characters.
    /// </summary>
    public char[] ToCharArray()
    {
        return _value.ToCharArray();
    }

    /// <summary>
    /// Returns the language tag as a string, without any formatting applied.
    /// </summary>
    public override string ToString()
    {
        return ToString(default, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Returns the language tag as a string, formatted as recommended in RFC5646.
    /// </summary>
    /// <returns>The language tag as a string, formatted as recommended in RFC5646.</returns>
    public string ToStringFormatted()
    {
        return ToString("N", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Returns the language tag as a string, with all characters converted to lowercase.
    /// </summary>
    public string ToStringLower()
    {
        return _value.ToStringLower();
    }

    /// <summary>
    /// Returns the language tag as a string, with all characters converted to uppercase.
    /// </summary>
    public string ToStringUpper()
    {
        return _value.ToStringUpper();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Use an empty format for the value unchanged, <c>N</c> or <c>n</c> for the casing that RFC 5646 recommends,
    /// <c>L</c> or <c>l</c> for lowercase, or <c>U</c> or <c>u</c> for uppercase.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public bool TryFormat(
        Span<byte> utf8Destination,
        out int bytesWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        EnsureValidFormat(format);

        if (format is not ("N" or "n"))
        {
            return _value.TryFormat(utf8Destination, out bytesWritten, format, provider);
        }

        // Each ASCII character takes one byte. Share the casing rules and the short-buffer check.
        Span<char> characters = stackalloc char[Math.Min(utf8Destination.Length, MaxLength)];
        if (!TryFormat(characters, out var charsWritten, format, provider))
        {
            bytesWritten = 0;
            return false;
        }

        return Ascii.FromUtf16(characters[..charsWritten], utf8Destination, out bytesWritten) == OperationStatus.Done;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Use an empty format for the value unchanged, <c>N</c> or <c>n</c> for the casing that RFC 5646 recommends,
    /// <c>L</c> or <c>l</c> for lowercase, or <c>U</c> or <c>u</c> for uppercase.
    /// </remarks>
    /// <exception cref="FormatException">The format is unsupported.</exception>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        EnsureValidFormat(format);

        if (format is not ("N" or "n"))
        {
            return _value.TryFormat(destination, out charsWritten, format, provider);
        }

        if (destination.Length < _value.Length)
        {
            charsWritten = 0;
            return false;
        }

        FormatNormalized(_value, destination);
        charsWritten = _value.Length;
        return true;

        static void FormatNormalized(AsciiString value, Span<char> destination)
        {
            // RFC 5646 section 2.1.1 gives two exceptions to lower case before a singleton.
            // Uppercase two-letter regions and title-case four-letter scripts.
            var bytes = value.AsBytes();
            _ = Ascii.ToLower(bytes, destination, out _);

            var languageLength = bytes.IndexOf((byte)'-');

            if (languageLength < 0)
            {
                return;
            }

            // A one-letter language subtag is itself a singleton.
            var previousSingleton = languageLength == 1;
            var start = languageLength + 1;

            while (!previousSingleton && start < bytes.Length)
            {
                var length = bytes[start..].IndexOf((byte)'-');

                if (length < 0)
                {
                    length = bytes.Length - start;
                }

                if (length == 2)
                {
                    _ = Ascii.ToUpperInPlace(destination.Slice(start, 2), out _);
                }
                else if (length == 4)
                {
                    _ = Ascii.ToUpperInPlace(destination.Slice(start, 1), out _);
                }

                previousSingleton = length == 1;
                start += length + 1;
            }
        }
    }

    // Both overloads check the format before the buffer, so false always means that a longer buffer will do.
    private static void EnsureValidFormat(ReadOnlySpan<char> format)
    {
        if (format is not ("" or "N" or "n" or "L" or "l" or "U" or "u"))
        {
            ThrowHelper.ThrowFormatException("Expected an empty format, N, n, L, l, U or u.");
        }
    }

    /// <summary>
    /// Gets the <see cref="CultureInfo"/> represented by the current value.
    /// </summary>
    public CultureInfo GetCultureInfo()
    {
        return CultureInfo.GetCultureInfo(_value.ToString());
    }

    /// <summary>
    /// Gets the <see cref="LanguageTag"/> for <see cref="CultureInfo.CurrentCulture"/>.
    /// </summary>
    public static LanguageTag CurrentCulture => FromCultureInfo(CultureInfo.CurrentCulture);

    /// <summary>
    /// Gets the <see cref="LanguageTag"/> for <see cref="CultureInfo.CurrentUICulture"/>.
    /// </summary>
    public static LanguageTag CurrentUICulture => FromCultureInfo(CultureInfo.CurrentUICulture);

    /// <summary>
    /// Determines whether the language part (the primary language subtag) of this language tag
    /// matches <paramref name="otherLangPart"/>.
    /// </summary>
    /// <param name="otherLangPart">The language part to compare against, as ASCII characters.</param>
    public bool LanguagePartEquals(ReadOnlySpan<AsciiChar> otherLangPart)
    {
        if (_value.IsEmpty)
        {
            return otherLangPart.IsEmpty;
        }

        return GetLanguagePartSpan().SequenceEqual(otherLangPart, AsciiCharComparer.IgnoreCase);
    }

    /// <summary>
    /// Gets the language part (the primary language subtag) of this language tag as a span of
    /// ASCII characters.
    /// </summary>
    public ReadOnlySpan<AsciiChar> GetLanguagePartSpan()
    {
        if (_value.IsEmpty)
        {
            return default;
        }

        var span = _value.AsSpan();
        var index = span.IndexOf((AsciiChar)'-');
        return index is < 0 or 1 ? span : span[..index];
    }

    /// <summary>
    /// Gets the language part (the primary language subtag) of this language tag as a new
    /// <see cref="LanguageTag"/>.
    /// </summary>
    public LanguageTag GetLanguagePart()
    {
        if (_value.IsEmpty)
        {
            return default;
        }

        var span = _value.AsSpan();
        var index = span.IndexOf((AsciiChar)'-');
        return index is < 0 or 1 ? this : new(_value[..index], true);
    }

    [GeneratedRegex(
        "^((?:(en-GB-oed|i-ami|i-bnn|i-default|i-enochian|i-hak|i-klingon|i-lux|i-mingo|i-navajo|i-pwn|i-tao|i-tay|i-tsu|sgn-BE-FR|sgn-BE-NL|sgn-CH-DE)|(art-lojban|cel-gaulish|no-bok|no-nyn|zh-guoyu|zh-hakka|zh-min|zh-min-nan|zh-xiang))|((?:([A-Za-z]{2,3}(-(?:[A-Za-z]{3}(-[A-Za-z]{3}){0,2}))?)|[A-Za-z]{4}|[A-Za-z]{5,8})(-(?:[A-Za-z]{4}))?(-(?:[A-Za-z]{2}|[0-9]{3}))?(-(?:[A-Za-z0-9]{5,8}|[0-9][A-Za-z0-9]{3}))*(-(?:[0-9A-WY-Za-wy-z](-[A-Za-z0-9]{2,8})+))*(-(?:x(-[A-Za-z0-9]{1,8})+))?)|(?:x(-[A-Za-z0-9]{1,8})+))\\z",
        RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        250
    )]
    private static partial Regex GetValidationRegex();

    /// <summary>
    /// A shared pool for caching strings created by <see cref="LanguageTag"/>.
    /// </summary>
    private static class LanguageTagStringPool
    {
        public static readonly StringPool Shared = new(128);
    }

    /// <summary>The language tag <c>en</c> (English).</summary>
    public static readonly LanguageTag English = FromValue((AsciiString)"en");

    /// <summary>The language tag <c>en-GB</c> (English, United Kingdom).</summary>
    public static readonly LanguageTag EnglishUk = FromValue((AsciiString)"en-GB");

    /// <summary>The language tag <c>en-US</c> (English, United States).</summary>
    public static readonly LanguageTag EnglishUs = FromValue((AsciiString)"en-US");

    /// <summary>The language tag <c>en-AU</c> (English, Australia).</summary>
    public static readonly LanguageTag EnglishAustralia = FromValue((AsciiString)"en-AU");

    /// <summary>The language tag <c>en-CA</c> (English, Canada).</summary>
    public static readonly LanguageTag EnglishCanada = FromValue((AsciiString)"en-CA");

    /// <summary>The language tag <c>en-IN</c> (English, India).</summary>
    public static readonly LanguageTag EnglishIndia = FromValue((AsciiString)"en-IN");

    /// <summary>The language tag <c>en-IE</c> (English, Ireland).</summary>
    public static readonly LanguageTag EnglishIreland = FromValue((AsciiString)"en-IE");

    /// <summary>The language tag <c>en-NZ</c> (English, New Zealand).</summary>
    public static readonly LanguageTag EnglishNewZealand = FromValue((AsciiString)"en-NZ");

    /// <summary>The language tag <c>en-ZA</c> (English, South Africa).</summary>
    public static readonly LanguageTag EnglishSouthAfrica = FromValue((AsciiString)"en-ZA");

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        Span<byte> buffer = stackalloc byte[MaxLength];
        _ = Ascii.ToLower(_value.AsBytes(), buffer, out var length);
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(buffer[..length]);
    }
}
