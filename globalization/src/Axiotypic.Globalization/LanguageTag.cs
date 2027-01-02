// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Globalization;

/// <summary>
/// A language tag as defined by <see href="https://www.rfc-editor.org/rfc/rfc5646.html">RFC 5646</see>.
/// </summary>
/// <remarks>
/// <para>
/// The parser checks syntax and rejects tags longer than <see cref="MaxLength"/> characters, repeated variants and
/// repeated extension singletons. It does not check subtags against the IANA registry.
/// </para>
/// <para>
/// The default value formats as empty text, which the parser rejects. Writing the default value to JSON throws
/// <see cref="InvalidOperationException"/>.
/// </para>
/// </remarks>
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

    /// <summary>
    /// Checks whether the value meets the length and syntax rules of <see cref="LanguageTag"/>.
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
    /// <exception cref="ArgumentNullException"><paramref name="cultureInfo"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The culture's name exceeds <see cref="MaxLength"/> or fails the syntax check, for example if it contains
    /// an underscore.
    /// </exception>
    public static LanguageTag FromCultureInfo(CultureInfo cultureInfo)
    {
        ArgumentNullException.ThrowIfNull(cultureInfo);
        var name = cultureInfo.Name;
        return TryParseInvariant(name.Length == 0 ? "und" : name, out var tag)
            ? tag
            : throw new ArgumentOutOfRangeException(nameof(cultureInfo), "The culture name is not a language tag.");
    }

    /// <summary>
    /// Creates a <see cref="LanguageTag"/> from the specified string.
    /// </summary>
    /// <param name="languageTag">The language tag string.</param>
    /// <exception cref="ArgumentNullException"><paramref name="languageTag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The ASCII input is malformed or exceeds <see cref="MaxLength"/>.</exception>
    /// <exception cref="FormatException"><paramref name="languageTag"/> contains a character that is not ASCII.</exception>
    public static LanguageTag FromString(string languageTag)
    {
        ArgumentNullException.ThrowIfNull(languageTag);
        return FromCharSpan(languageTag);
    }

    /// <summary>
    /// Creates a <see cref="LanguageTag"/> from the specified UTF-8 byte span.
    /// </summary>
    /// <param name="languageTag">The language tag bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException">The ASCII input is malformed or exceeds <see cref="MaxLength"/>.</exception>
    /// <exception cref="FormatException"><paramref name="languageTag"/> contains a byte that is not ASCII.</exception>
    public static LanguageTag FromByteSpan(ReadOnlySpan<byte> languageTag)
    {
        return TryParse(languageTag, null, out var tag)
            ? tag
            : throw InvalidTag(nameof(languageTag), Ascii.IsValid(languageTag));
    }

    /// <summary>
    /// Creates a <see cref="LanguageTag"/> from the specified character span.
    /// </summary>
    /// <param name="languageTag">The language tag characters.</param>
    /// <exception cref="ArgumentOutOfRangeException">The ASCII input is malformed or exceeds <see cref="MaxLength"/>.</exception>
    /// <exception cref="FormatException"><paramref name="languageTag"/> contains a character that is not ASCII.</exception>
    public static LanguageTag FromCharSpan(ReadOnlySpan<char> languageTag)
    {
        return TryParseInvariant(languageTag, out var tag)
            ? tag
            : throw InvalidTag(nameof(languageTag), Ascii.IsValid(languageTag));
    }

    // TryParse checks the length before copying. Only failures need a separate check for non-ASCII input.
    private static Exception InvalidTag(string parameterName, bool isAscii)
    {
        return isAscii
            ? new ArgumentOutOfRangeException(parameterName, "Invalid language tag.")
            : new FormatException("A language tag must contain only ASCII characters.");
    }

    /// <summary>
    /// Checks whether the value meets the length and syntax rules of <see cref="LanguageTag"/>.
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
    /// Checks whether the value meets the length and syntax rules of <see cref="LanguageTag"/>.
    /// </summary>
    /// <param name="value">The value to check, as UTF-8 bytes.</param>
    public static bool IsValidValue(ReadOnlySpan<byte> value)
    {
        switch (value.Length)
        {
            case < 2 or > MaxLength:
                return false;
            case 5 when value[2] == '-': // Two-letter language and region, as in en-GB.
                return AsciiChar.IsLetter(value[0])
                    && AsciiChar.IsLetter(value[1])
                    && AsciiChar.IsLetter(value[3])
                    && AsciiChar.IsLetter(value[4]);
            case 2: // Two-character primary language subtag only
                return AsciiChar.IsLetter(value[0])
                    && AsciiChar.IsLetter(value[1]);
            case 3 when value[1] != '-': // Leave short private-use tags such as x-a to the full check.
                return AsciiChar.IsLetter(value[0])
                    && AsciiChar.IsLetter(value[1])
                    && AsciiChar.IsLetter(value[2]);
            default:
                break;
        }

        return LanguageTagGrammar.IsValid(value);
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
    /// Returns the tag with the casing recommended in RFC 5646.
    /// </summary>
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
    /// Use an empty format, <c>G</c> or <c>g</c> for the value unchanged, <c>N</c> or <c>n</c> for the casing that
    /// RFC 5646 recommends, <c>L</c> or <c>l</c> for lowercase, or <c>U</c> or <c>u</c> for uppercase.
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
    /// Use an empty format, <c>G</c> or <c>g</c> for the value unchanged, <c>N</c> or <c>n</c> for the casing that
    /// RFC 5646 recommends, <c>L</c> or <c>l</c> for lowercase, or <c>U</c> or <c>u</c> for uppercase.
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
        if (format is not ("" or "G" or "g" or "N" or "n" or "L" or "l" or "U" or "u"))
        {
            ThrowHelper.ThrowFormatException("Expected an empty format, G, g, N, n, L, l, U or u.");
        }
    }

    /// <summary>
    /// Gets the <see cref="CultureInfo"/> that .NET has for this tag.
    /// </summary>
    /// <remarks>
    /// The culture depends on the host. For example, <c>en-x-custom</c> gives <c>en</c> where .NET takes its cultures from
    /// ICU, as it does by default, and keeps its whole name where .NET uses NLS on Windows. .NET keeps each culture that
    /// this returns until the process ends. Check a tag that comes from outside against the cultures you support before
    /// you call this, or many different tags could use up memory.
    /// </remarks>
    /// <exception cref="CultureNotFoundException">
    /// The host does not have the culture. For example, Windows refuses <c>de-u-co-phonebk</c> unless .NET uses NLS, and
    /// .NET has only the invariant culture in its invariant globalization mode.
    /// </exception>
    public CultureInfo GetCultureInfo()
    {
        return CultureInfo.GetCultureInfo(_value.ToString());
    }

    /// <summary>
    /// Gets the <see cref="LanguageTag"/> for <see cref="CultureInfo.CurrentCulture"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The culture's name exceeds <see cref="MaxLength"/> or fails the syntax check. See <see cref="FromCultureInfo"/>.
    /// </exception>
    public static LanguageTag CurrentCulture => FromCultureInfo(CultureInfo.CurrentCulture);

    /// <summary>
    /// Gets the <see cref="LanguageTag"/> for <see cref="CultureInfo.CurrentUICulture"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The culture's name exceeds <see cref="MaxLength"/> or fails the syntax check. See <see cref="FromCultureInfo"/>.
    /// </exception>
    public static LanguageTag CurrentUICulture => FromCultureInfo(CultureInfo.CurrentUICulture);

    /// <summary>
    /// Determines whether the language part (the primary language subtag) of this language tag
    /// matches <paramref name="otherLangPart"/>.
    /// </summary>
    /// <param name="otherLangPart">The language part to compare against, as ASCII characters.</param>
    public bool LanguagePartEquals(ReadOnlySpan<AsciiChar> otherLangPart)
    {
        return GetLanguagePartSpan().SequenceEqual(otherLangPart, AsciiCharComparer.IgnoreCase);
    }

    /// <summary>
    /// Gets the language part (the primary language subtag) of this language tag as a span of
    /// ASCII characters. A tag that has none, such as <c>x-custom</c> or <c>i-klingon</c>, gives the whole tag.
    /// </summary>
    public ReadOnlySpan<AsciiChar> GetLanguagePartSpan()
    {
        var span = _value.AsSpan();
        var index = span.IndexOf((AsciiChar)'-');

        // A one-letter first subtag, as in x-custom or i-klingon, is not a language.
        return index is < 0 or 1 ? span : span[..index];
    }

    /// <summary>
    /// Gets the language part (the primary language subtag) of this language tag as a new
    /// <see cref="LanguageTag"/>. A tag that has none, such as <c>x-custom</c> or <c>i-klingon</c>, gives the whole tag.
    /// </summary>
    public LanguageTag GetLanguagePart()
    {
        var length = GetLanguagePartSpan().Length;
        return length == Length ? this : new(_value[..length], true);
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
