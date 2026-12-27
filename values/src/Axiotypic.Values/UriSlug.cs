// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Values.Runtime.InteropServices;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// A path of slash-separated segments containing lowercase ASCII letters, digits and hyphens.
/// The path can be empty, but individual segments cannot.
/// </summary>
[ComparableValue]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<UriSlug, AsciiString>))]
[StructLayout(LayoutKind.Sequential)]
public readonly partial struct UriSlug
    : IComparableValue<UriSlug, AsciiString>,
      IUtf8SpanSerializable<UriSlug>
{
    /// <summary>The path-segment separator ('/').</summary>
    public static readonly AsciiChar Separator = (AsciiChar)'/';
    /// <summary>The dash character ('-').</summary>
    public static readonly AsciiChar Dash = (AsciiChar)'-';

    /// <summary>
    /// An empty <see cref="UriSlug"/>.
    /// </summary>
    public static readonly UriSlug Empty = new(default, true);

    /// <summary>
    /// The maximum length, in characters, of a <see cref="UriSlug"/>.
    /// </summary>
    public const int MaxLength = 512;

    /// <summary>
    /// Gets the maximum number of bytes required when serializing a <see cref="UriSlug"/> as UTF-8.
    /// </summary>
    public static int MaxSerializedByteLength => MaxLength;

    /// <summary>
    /// Gets the maximum number of characters required when serializing a <see cref="UriSlug"/> as text.
    /// </summary>
    public static int MaxSerializedCharLength => MaxLength;

    /// <summary>
    /// Initializes a new <see cref="UriSlug"/> from the supplied <see cref="AsciiString"/>, validating its contents.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="path"/> is not a valid <see cref="UriSlug"/>.
    /// </exception>
    public UriSlug(AsciiString path)
    {
        this = ValueExtensions.Create<UriSlug, AsciiString>(path, nameof(path));
    }

    /// <summary>
    /// Initializes a new <see cref="UriSlug"/> by parsing the supplied string as ASCII.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="path"/> is ASCII but is not a valid <see cref="UriSlug"/>.
    /// </exception>
    /// <exception cref="FormatException"><paramref name="path"/> contains a non-ASCII character.</exception>
    public UriSlug(string path) : this(UriPathHelper.ParseAscii(path, MaxLength))
    {
    }

    /// <summary>
    /// Initializes a new <see cref="UriSlug"/> with a copy of the supplied ASCII characters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="path"/> is not a valid <see cref="UriSlug"/>.
    /// </exception>
    public UriSlug(ReadOnlyMemory<AsciiChar> path) : this(new AsciiString(UriPathHelper.CheckLength(path, MaxLength)))
    {
    }

    /// <summary>
    /// Gets the <see cref="AsciiChar"/> at the specified index in the slug.
    /// </summary>
    public AsciiChar this[int index] => _value[index];

    /// <summary>
    /// Returns a sub-range of the underlying value as an <see cref="AsciiString"/>.
    /// </summary>
    public AsciiString Slice(int start, int length)
    {
        return _value.Slice(start, length);
    }

    /// <summary>
    /// Gets a read-only span over the underlying ASCII characters.
    /// </summary>
    public ReadOnlySpan<AsciiChar> Span => _value.AsSpan();

    /// <summary>
    /// Gets a value indicating whether the slug is empty.
    /// </summary>
    public bool IsEmpty => _value.IsEmpty;

    /// <summary>
    /// Gets the length of the slug, in characters.
    /// </summary>
    public int Length => _value.Length;

    /// <summary>
    /// Determines whether this slug ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(ReadOnlySpan<char> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this slug ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(string value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this slug ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(UriSlug value)
    {
        return _value.EndsWith(value._value);
    }

    /// <summary>
    /// Determines whether this slug ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(AsciiString value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this slug ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(ReadOnlySpan<byte> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this slug ends with the specified character.
    /// </summary>
    public bool EndsWith(AsciiChar value)
    {
        return !_value.IsEmpty && _value[_value.Length - 1] == value;
    }

    /// <summary>
    /// Determines whether this slug is equal to the supplied string using an ordinal comparison.
    /// </summary>
    public bool Equals(string? value)
    {
        return _value.Equals(value);
    }

    /// <summary>
    /// Determines whether this slug is equal to the supplied character span using an ordinal comparison.
    /// </summary>
    public bool Equals(ReadOnlySpan<char> value)
    {
        return _value.Equals(value);
    }

    /// <summary>
    /// Determines whether this slug is equal to the supplied ASCII span using an ordinal comparison.
    /// </summary>
    public bool Equals(ReadOnlySpan<AsciiChar> value)
    {
        return _value.Equals(value);
    }

    /// <summary>
    /// Returns the zero-based index of the first occurrence of <paramref name="c"/>, or -1 if not found.
    /// </summary>
    public int IndexOf(AsciiChar c)
    {
        return _value.IndexOf(c);
    }

    /// <summary>
    /// Returns the zero-based index of the last occurrence of <paramref name="c"/>, or -1 if not found.
    /// </summary>
    public int LastIndexOf(AsciiChar c)
    {
        return _value.LastIndexOf(c);
    }

    /// <summary>
    /// Returns the parent slug (the portion before the last <see cref="Separator"/>),
    /// or <see langword="null"/> if there is no parent.
    /// </summary>
    public UriSlug? GetParent()
    {
        if (!_value.IsEmpty)
        {
            var lastSlashIndex = _value.LastIndexOf(Separator);

            if (lastSlashIndex > 0)
            {
                return new UriSlug(_value[..lastSlashIndex], true);
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the number of segments in the slug (segments are separated by <see cref="Separator"/>).
    /// </summary>
    public int GetSegmentCount()
    {
        return Length == 0 ? 0 : _value.AsSpan().Count((AsciiChar)'/') + 1;
    }

    /// <summary>
    /// Determines whether this slug begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(ReadOnlySpan<char> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this slug begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(string value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this slug begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(UriSlug value)
    {
        return _value.StartsWith(value._value);
    }

    /// <summary>
    /// Determines whether this slug begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(AsciiString value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this slug begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(ReadOnlySpan<byte> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this slug begins with the specified character.
    /// </summary>
    public bool StartsWith(AsciiChar value)
    {
        return !_value.IsEmpty && _value[0] == value;
    }

    private const string ValidChars = "abcdefghijklmnopqrstuvwxyz0123456789-/";
    private static readonly SearchValues<char> s_validChars = SearchValues.Create(ValidChars);
    private static readonly SearchValues<byte> s_validBytes = SearchValues.Create(Encoding.ASCII.GetBytes(ValidChars));

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriSlug"/>.
    /// </summary>
    public static bool IsValidValue(AsciiString value)
    {
        return IsValidValue(value.AsSpan(), false);
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriSlug"/>.
    /// </summary>
    public static bool IsValidValue(ReadOnlySpan<AsciiChar> value)
    {
        return IsValidValue(value, false);
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriSlug"/>,
    /// optionally permitting one <see cref="Separator"/> at the start and one at the end. Two together are never valid.
    /// </summary>
    public static bool IsValidValue(ReadOnlySpan<AsciiChar> value, bool ignoreLeadingTrailingSlashes)
    {
        var bytes = value.AsBytes();
        return bytes.IsEmpty
            || (bytes.Length <= MaxLength
                && !bytes.ContainsAnyExcept(s_validBytes)
                && (ignoreLeadingTrailingSlashes || (bytes[0] != (byte)'/' && bytes[^1] != (byte)'/'))
                && bytes.IndexOf("//"u8) < 0);
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriSlug"/>.
    /// </summary>
    public static bool IsValidValue(ReadOnlySpan<char> value)
    {
        return IsValidValue(value, false);
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriSlug"/>,
    /// optionally permitting one <see cref="Separator"/> at the start and one at the end. Two together are never valid.
    /// </summary>
    public static bool IsValidValue(ReadOnlySpan<char> value, bool ignoreLeadingTrailingSlashes)
    {
        return value.IsEmpty
            || (value.Length <= MaxLength
                && !value.ContainsAnyExcept(s_validChars)
                && (ignoreLeadingTrailingSlashes || (value[0] != '/' && value[^1] != '/'))
                && value.IndexOf("//") < 0);
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriSlug"/>.
    /// </summary>
    public static bool IsValidValue(string value)
    {
        return IsValidValue(value.AsSpan());
    }

    /// <summary>
    /// Attempts to parse the supplied character span as a <see cref="UriSlug"/>, lower-casing the
    /// input and removing one '/' from each end.
    /// </summary>
    public static bool TryParseSanitized(ReadOnlySpan<char> s, out UriSlug value)
    {
        return UriPathHelper.TryParseSanitized(s, out value);
    }

    /// <summary>
    /// Attempts to parse the supplied string as a <see cref="UriSlug"/>, lower-casing the
    /// input and removing one '/' from each end. A <see langword="null"/> string gives an empty path.
    /// </summary>
    public static bool TryParseSanitized(string? s, out UriSlug value)
    {
        return TryParseSanitized(s.AsSpan(), out value);
    }

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> by appending the <paramref name="path"/> to the current path.
    /// Empty paths are skipped.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The combined path exceeds <see cref="MaxLength"/>.</exception>
    public UriSlug Append(UriSlug path)
    {
        return new(UriPathHelper.Join(MaxLength, _value, (path._value, nameof(path))), skipValidation: true);
    }

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> by appending <paramref name="path1"/> and <paramref name="path2"/>
    /// to the current slug, skipping empty paths.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The combined path exceeds <see cref="MaxLength"/>.</exception>
    public UriSlug Append(UriSlug path1, UriSlug path2)
    {
        return new(UriPathHelper.Join(MaxLength, _value,
            (path1._value, nameof(path1)), (path2._value, nameof(path2))), skipValidation: true);
    }

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> by appending <paramref name="path1"/>, <paramref name="path2"/>
    /// and <paramref name="path3"/> to the current slug, skipping empty paths.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The combined path exceeds <see cref="MaxLength"/>.</exception>
    public UriSlug Append(UriSlug path1, UriSlug path2, UriSlug path3)
    {
        return new(UriPathHelper.Join(MaxLength, _value,
            (path1._value, nameof(path1)), (path2._value, nameof(path2)), (path3._value, nameof(path3))), skipValidation: true);
    }

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> by appending the supplied text, which can have more than one segment.
    /// Empty text adds nothing.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="path"/> contains a non-ASCII character.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="path"/> is invalid or the combined path exceeds <see cref="MaxLength"/>.
    /// </exception>
    public UriSlug AppendSegment(string path)
    {
        return Append(new(path));
    }

    /// <summary>
    /// Returns the part of the path from the specified index to its end, without a '/' at the start.
    /// </summary>
    public UriSlug Subpath(int startIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(startIndex, _value.Length);

        if (_value.IsEmpty)
        {
            return Empty;
        }

        var span = _value.AsSpan();

        while (startIndex < span.Length && span[startIndex] == '/')
        {
            startIndex++;
        }

        return new(_value[startIndex..span.Length], true);
    }

    /// <summary>
    /// Surrounds a nonempty path with slashes. An empty path becomes '/'.
    /// </summary>
    public string ToAbsolutePath()
    {
        return UriPathHelper.ToAbsolutePath(_value);
    }

    /// <summary>
    /// Returns the part of the path from the specified index to its end, without a '/' at the start.
    /// </summary>
    public string Substring(int startIndex)
    {
        return Subpath(startIndex).ToString();
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Explicitly converts a string to a <see cref="UriSlug"/> by parsing it with the invariant culture.
    /// </summary>
    public static explicit operator UriSlug(string value)
    {
        return Parse(value, CultureInfo.InvariantCulture);
    }

#pragma warning restore CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> from the supplied <see cref="UriAsciiPath"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="uriAsciiPath"/> is not a valid <see cref="UriSlug"/>.
    /// </exception>
    public static UriSlug FromUriAsciiPath(UriAsciiPath uriAsciiPath)
    {
        return ValueExtensions.Create<UriSlug, AsciiString>((AsciiString)uriAsciiPath, nameof(uriAsciiPath));
    }

    /// <inheritdoc/>
    public static UriSlug Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
    {
        if (TryParse(utf8Text, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Invalid {nameof(UriSlug)} value.");
        return default; // unreachable
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out UriSlug result)
    {
        if (!IsValidValue(ValuesMarshal.AsAsciiChars(utf8Text)))
        {
            result = default;
            return false;
        }

        if (!AsciiString.TryParse(utf8Text, provider, out var asciiString))
        {
            result = default;
            return false;
        }

        result = new(asciiString, skipValidation: true);
        return true;
    }
}
