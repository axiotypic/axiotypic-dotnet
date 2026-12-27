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
/// A path containing only <see href="https://datatracker.ietf.org/doc/html/rfc3986#section-2.3">
/// Unreserved Characters</see> - ASCII letters, digits, '-', '.', '_' and '~'.
/// Forward slashes separate segments. Nonempty paths cannot contain empty segments or
/// the segments <c>.</c> and <c>..</c>.
/// </summary>
[ComparableValue]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<UriAsciiPath, AsciiString>))]
[StructLayout(LayoutKind.Sequential)]
public readonly partial struct UriAsciiPath
    : IComparableValue<UriAsciiPath, AsciiString>,
      IUtf8SpanSerializable<UriAsciiPath>
{
    /// <summary>The path-segment separator ('/').</summary>
    public static readonly AsciiChar Separator = (AsciiChar)'/';
    /// <summary>The dash character ('-').</summary>
    public static readonly AsciiChar Dash = (AsciiChar)'-';
    /// <summary>The full-stop character ('.').</summary>
    public static readonly AsciiChar Stop = (AsciiChar)'.';
    /// <summary>The underscore character ('_').</summary>
    public static readonly AsciiChar Underscore = (AsciiChar)'_';
    /// <summary>The tilde character ('~').</summary>
    public static readonly AsciiChar Tilde = (AsciiChar)'~';

    /// <summary>
    /// An empty <see cref="UriAsciiPath"/>.
    /// </summary>
    public static readonly UriAsciiPath Empty = new(default, true);

    /// <summary>
    /// The maximum length, in characters, of a <see cref="UriAsciiPath"/>.
    /// </summary>
    public const int MaxLength = 1024;

    /// <summary>
    /// Gets the maximum number of bytes required when serializing a <see cref="UriAsciiPath"/> as UTF-8.
    /// </summary>
    public static int MaxSerializedByteLength => MaxLength;

    /// <summary>
    /// Gets the maximum number of characters required when serializing a <see cref="UriAsciiPath"/> as text.
    /// </summary>
    public static int MaxSerializedCharLength => MaxLength;

    /// <summary>
    /// Initializes a new <see cref="UriAsciiPath"/> from the supplied <see cref="AsciiString"/>, validating its contents.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="path"/> is not a valid <see cref="UriAsciiPath"/>.
    /// </exception>
    public UriAsciiPath(AsciiString path)
    {
        this = ValueExtensions.Create<UriAsciiPath, AsciiString>(path, nameof(path));
    }

    /// <summary>
    /// Initializes a new <see cref="UriAsciiPath"/> by parsing the supplied string as ASCII.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="path"/> is ASCII but is not a valid <see cref="UriAsciiPath"/>.
    /// </exception>
    /// <exception cref="FormatException"><paramref name="path"/> contains a non-ASCII character.</exception>
    public UriAsciiPath(string path) : this(UriPathHelper.ParseAscii(path, MaxLength))
    {
    }

    /// <summary>
    /// Initializes a new <see cref="UriAsciiPath"/> with a copy of the supplied ASCII characters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="path"/> is not a valid <see cref="UriAsciiPath"/>.
    /// </exception>
    public UriAsciiPath(ReadOnlyMemory<AsciiChar> path) : this(new AsciiString(UriPathHelper.CheckLength(path, MaxLength)))
    {
    }

    /// <summary>
    /// Gets the <see cref="AsciiChar"/> at the specified index in the path.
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
    /// Gets a value indicating whether the path is empty.
    /// </summary>
    public bool IsEmpty => _value.IsEmpty;

    /// <summary>
    /// Gets the length of the path, in characters.
    /// </summary>
    public int Length => _value.Length;

    /// <summary>
    /// Determines whether this path ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(ReadOnlySpan<char> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this path ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(string value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this path ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(UriAsciiPath value)
    {
        return _value.EndsWith(value._value);
    }

    /// <summary>
    /// Determines whether this path ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(AsciiString value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this path ends with <paramref name="value"/>.
    /// </summary>
    public bool EndsWith(ReadOnlySpan<byte> value)
    {
        return _value.EndsWith(value);
    }

    /// <summary>
    /// Determines whether this path ends with the specified character.
    /// </summary>
    public bool EndsWith(AsciiChar value)
    {
        return !_value.IsEmpty && _value[_value.Length - 1] == value;
    }

    /// <summary>
    /// Determines whether this path is equal to the supplied string using an ordinal comparison.
    /// </summary>
    public bool Equals(string? value)
    {
        return _value.Equals(value);
    }

    /// <summary>
    /// Determines whether this path is equal to the supplied character span using an ordinal comparison.
    /// </summary>
    public bool Equals(ReadOnlySpan<char> value)
    {
        return _value.Equals(value);
    }

    /// <summary>
    /// Determines whether this path is equal to the supplied ASCII span using an ordinal comparison.
    /// </summary>
    public bool Equals(ReadOnlySpan<AsciiChar> value)
    {
        return _value.Equals(value);
    }

    /// <summary>
    /// Determines whether this path is equal to <paramref name="other"/>, ignoring case.
    /// </summary>
    public bool EqualsIgnoreCase(UriAsciiPath other)
    {
        return _value.EqualsIgnoreCase(other._value);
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
    /// Returns the parent path (the portion before the last <see cref="Separator"/>),
    /// or <see langword="null"/> if there is no parent.
    /// </summary>
    public UriAsciiPath? GetParent()
    {
        if (!_value.IsEmpty)
        {
            var lastSlashIndex = _value.LastIndexOf(Separator);

            if (lastSlashIndex > 0)
            {
                return new UriAsciiPath(_value[..lastSlashIndex], true);
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the number of segments in the path (segments are separated by <see cref="Separator"/>).
    /// </summary>
    public int GetSegmentCount()
    {
        return Length == 0 ? 0 : _value.AsSpan().Count((AsciiChar)'/') + 1;
    }

    /// <summary>
    /// Determines whether this path begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(ReadOnlySpan<char> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this path begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(string value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this path begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(UriAsciiPath value)
    {
        return _value.StartsWith(value._value);
    }

    /// <summary>
    /// Determines whether this path begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(AsciiString value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this path begins with <paramref name="value"/>.
    /// </summary>
    public bool StartsWith(ReadOnlySpan<byte> value)
    {
        return _value.StartsWith(value);
    }

    /// <summary>
    /// Determines whether this path begins with the specified character.
    /// </summary>
    public bool StartsWith(AsciiChar value)
    {
        return !_value.IsEmpty && _value[0] == value;
    }

    /// <summary>
    /// Returns a new <see cref="UriAsciiPath"/> with all characters converted to lower case.
    /// </summary>
    public UriAsciiPath ToLower()
    {
        return new(_value.ToLower(), false);
    }

    /// <summary>
    /// Returns a new <see cref="UriAsciiPath"/> with all characters converted to upper case.
    /// </summary>
    public UriAsciiPath ToUpper()
    {
        return new(_value.ToUpper(), false);
    }

    /// <summary>
    /// Returns the path as a lower-case string.
    /// </summary>
    public string ToStringLower()
    {
        return _value.ToStringLower();
    }

    /// <summary>
    /// Returns the path as an upper-case string.
    /// </summary>
    public string ToStringUpper()
    {
        return _value.ToStringUpper();
    }

    private const string ValidChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~/";
    private static readonly SearchValues<char> s_validChars = SearchValues.Create(ValidChars);
    private static readonly SearchValues<byte> s_validBytes = SearchValues.Create(Encoding.ASCII.GetBytes(ValidChars));

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriAsciiPath"/>.
    /// </summary>
    public static bool IsValidValue(AsciiString value)
    {
        return IsValidValue(value.AsSpan());
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriAsciiPath"/>.
    /// </summary>
    public static bool IsValidValue(ReadOnlySpan<AsciiChar> value)
    {
        var bytes = value.AsBytes();
        return bytes.IsEmpty
            || (bytes.Length <= MaxLength
                && !bytes.ContainsAnyExcept(s_validBytes)
                && HasValidSegments(bytes, (byte)'/', (byte)'.'));
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriAsciiPath"/>.
    /// </summary>
    public static bool IsValidValue(ReadOnlySpan<char> value)
    {
        return value.IsEmpty
            || (value.Length <= MaxLength
                && !value.ContainsAnyExcept(s_validChars)
                && HasValidSegments(value, '/', '.'));
    }

    // No segment can be empty, "." or "..".
    private static bool HasValidSegments<T>(ReadOnlySpan<T> path, T separator, T stop)
        where T : IEquatable<T>
    {
        while (true)
        {
            var length = path.IndexOf(separator);
            var segment = length < 0 ? path : path[..length];

            if (segment.IsEmpty || (segment.Length <= 2 && !segment.ContainsAnyExcept(stop)))
            {
                return false;
            }

            if (length < 0)
            {
                return true;
            }

            path = path[(length + 1)..];
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="UriAsciiPath"/>.
    /// </summary>
    public static bool IsValidValue(string value)
    {
        return IsValidValue(value.AsSpan());
    }

    /// <summary>
    /// Attempts to parse the supplied character span as a <see cref="UriAsciiPath"/>, lower-casing the
    /// input and removing one '/' from each end.
    /// </summary>
    public static bool TryParseSanitized(ReadOnlySpan<char> s, out UriAsciiPath value)
    {
        return UriPathHelper.TryParseSanitized(s, out value);
    }

    /// <summary>
    /// Attempts to parse the supplied string as a <see cref="UriAsciiPath"/>, lower-casing the
    /// input and removing one '/' from each end. A <see langword="null"/> string gives an empty path.
    /// </summary>
    public static bool TryParseSanitized(string? s, out UriAsciiPath value)
    {
        return TryParseSanitized(s.AsSpan(), out value);
    }

    /// <summary>
    /// Creates a new <see cref="UriAsciiPath"/> by appending the <paramref name="path"/> to the current path.
    /// Empty paths are skipped.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The combined path exceeds <see cref="MaxLength"/>.</exception>
    public UriAsciiPath Append(UriAsciiPath path)
    {
        return new(UriPathHelper.Join(MaxLength, _value, (path._value, nameof(path))), skipValidation: true);
    }

    /// <inheritdoc/>
    public static UriAsciiPath Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
    {
        if (TryParse(utf8Text, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Invalid {nameof(UriAsciiPath)} value.");
        return default; // unreachable
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out UriAsciiPath result)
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

    /// <summary>
    /// Creates a new <see cref="UriAsciiPath"/> by appending <paramref name="path1"/> and <paramref name="path2"/>
    /// to the current path, skipping empty paths.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The combined path exceeds <see cref="MaxLength"/>.</exception>
    public UriAsciiPath Append(UriAsciiPath path1, UriAsciiPath path2)
    {
        return new(UriPathHelper.Join(MaxLength, _value,
            (path1._value, nameof(path1)), (path2._value, nameof(path2))), skipValidation: true);
    }

    /// <summary>
    /// Creates a new <see cref="UriAsciiPath"/> by appending <paramref name="path1"/>, <paramref name="path2"/>
    /// and <paramref name="path3"/> to the current path, skipping empty paths.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The combined path exceeds <see cref="MaxLength"/>.</exception>
    public UriAsciiPath Append(UriAsciiPath path1, UriAsciiPath path2, UriAsciiPath path3)
    {
        return new(UriPathHelper.Join(MaxLength, _value,
            (path1._value, nameof(path1)), (path2._value, nameof(path2)), (path3._value, nameof(path3))), skipValidation: true);
    }

    /// <summary>
    /// Creates a new <see cref="UriAsciiPath"/> by appending the supplied text, which can have more than one segment.
    /// Empty text adds nothing.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="path"/> contains a non-ASCII character.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="path"/> is invalid or the combined path exceeds <see cref="MaxLength"/>.
    /// </exception>
    public UriAsciiPath AppendSegment(string path)
    {
        return Append(new(path));
    }

    /// <summary>
    /// Returns the part of the path from the specified index to its end, without a '/' at the start.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startIndex"/> is outside the path, or the rest of
    /// the path is not valid because it starts with a <c>.</c> or <c>..</c> segment.</exception>
    public UriAsciiPath Subpath(int startIndex)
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

        var remainingLength = span.Length - startIndex;

        return remainingLength == 0
            ? Empty
            : ValueExtensions.Create<UriAsciiPath, AsciiString>(_value.Slice(startIndex, remainingLength), nameof(startIndex));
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
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startIndex"/> is outside the path, or the rest of
    /// the path is not valid because it starts with a <c>.</c> or <c>..</c> segment.</exception>
    public string Substring(int startIndex)
    {
        return Subpath(startIndex).ToString();
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Explicitly converts a string to a <see cref="UriAsciiPath"/> by parsing it with the invariant culture.
    /// </summary>
    public static explicit operator UriAsciiPath(string value)
    {
        return Parse(value, CultureInfo.InvariantCulture);
    }

#pragma warning restore CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Creates a new <see cref="UriPath"/> from this <see cref="UriAsciiPath"/>.
    /// </summary>
    [Obsolete("UriPath has been renamed to UriSlug. Use ToUriSlug instead.")]
#pragma warning disable CS0618 // Type or member is obsolete
    public UriPath ToUriPath()
    {
        return UriPath.FromUriAsciiPath(this);
    }
#pragma warning restore CS0618 // Type or member is obsolete

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> from this <see cref="UriAsciiPath"/>.
    /// </summary>
    public UriSlug ToUriSlug()
    {
        return UriSlug.FromUriAsciiPath(this);
    }
}
