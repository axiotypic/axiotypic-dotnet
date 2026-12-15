// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Runtime.Helpers;
using Axiotypic.Values.Runtime.InteropServices;
using Axiotypic.Values.Text.Json.Serialization;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Values;

/// <summary>
/// A path containing only lowercase ASCII letters and digits, hyphens ('-') and
/// forward slashes ('/') at locations other than the first and last character.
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
    /// Initialises a new <see cref="UriSlug"/> from the supplied <see cref="AsciiString"/>, validating its contents.
    /// </summary>
    public UriSlug(AsciiString path) : this(path, false)
    {
    }

    /// <summary>
    /// Initialises a new <see cref="UriSlug"/> by parsing the supplied string as ASCII.
    /// </summary>
    public UriSlug(string path) : this(AsciiString.Parse(path, null), false)
    {
    }

    /// <summary>
    /// Initialises a new <see cref="UriSlug"/> from the supplied ASCII memory region, validating its contents.
    /// </summary>
    public UriSlug(ReadOnlyMemory<AsciiChar> path) : this(new(path), false)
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
                return new UriSlug(_value.Slice(0, lastSlashIndex), true);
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

    private static string GetString(ReadOnlySpan<char> s)
    {
        return UriPathStringPool.Shared.GetOrAdd(s);
    }

    private static bool IsValidOuterChar(AsciiChar c)
    {
        return AsciiChar.IsLetterLower(c) || AsciiChar.IsDigit(c) || c == Dash;
    }

    private static bool IsValidOuterChar(char c)
    {
        return AsciiChar.IsLetterLower(c) || char.IsAsciiDigit(c) || c == Dash;
    }

    private static bool IsValidInnerChar(AsciiChar c)
    {
        return IsValidOuterChar(c) || c == Separator;
    }

    private static bool IsValidInnerChar(char c)
    {
        return IsValidOuterChar(c) || c == Separator;
    }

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
    /// optionally permitting leading or trailing <see cref="Separator"/> characters.
    /// </summary>
    public static bool IsValidValue(ReadOnlySpan<AsciiChar> value, bool ignoreLeadingTrailingSlashes)
    {
        if (value.IsEmpty)
        {
            return true;
        }

        if (value.Length > MaxLength)
        {
            return false;
        }

        if (value.Length == 1)
        {
            return IsValidOuterChar(value[0]);
        }

        if (!(IsValidOuterChar(value[0]) || (ignoreLeadingTrailingSlashes && value[0] == Separator)))
        {
            return false;
        }

        if (!(IsValidOuterChar(value[^1]) || (ignoreLeadingTrailingSlashes && value[^1] == Separator)))
        {
            return false;
        }

        var inner = value[1..^1];

        if (!inner.All(IsValidInnerChar))
        {
            return false;
        }

        for (var i = 1; i < value.Length; i++)
        {
            if (value[i] == Separator && value[i - 1] == Separator)
            {
                return false;
            }
        }

        return true;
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
    /// optionally permitting leading or trailing <see cref="Separator"/> characters.
    /// </summary>
    public static bool IsValidValue(ReadOnlySpan<char> value, bool ignoreLeadingTrailingSlashes)
    {
        if (value.IsEmpty)
        {
            return true;
        }

        if (value.Length > MaxLength)
        {
            return false;
        }

        if (value.Length == 1)
        {
            return IsValidOuterChar(value[0]);
        }

        if (!(IsValidOuterChar(value[0]) || (ignoreLeadingTrailingSlashes && value[0] == '/')))
        {
            return false;
        }

        if (!(IsValidOuterChar(value[^1]) || (ignoreLeadingTrailingSlashes && value[^1] == '/')))
        {
            return false;
        }

        for (var i = 1; i < value.Length - 1; i++)
        {
            if (!IsValidInnerChar(value[i]))
            {
                return false;
            }
        }

        for (var i = 1; i < value.Length; i++)
        {
            if (value[i] == '/' && value[i - 1] == '/')
            {
                return false;
            }
        }

        return true;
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
    /// input and trimming a single leading or trailing '/'.
    /// </summary>
    public static bool TryParseSanitised(ReadOnlySpan<char> s, out UriSlug value)
    {
        if (s.IsEmpty)
        {
            value = Empty;
            return true;
        }

        s = s.TrimOnce('/');

        if (s.IsEmpty)
        {
            value = Empty;
            return true;
        }

        if (s.Length <= MaxLength)
        {
            var rented = SpanOwner<char>.Empty;

            Span<char> buffer = MemoryThresholds.CanStackalloc<char>(s.Length)
                ? stackalloc char[s.Length]
                : (rented = SpanOwner<char>.Allocate(s.Length)).Span;

            using (rented)
            {
                var written = s.ToLowerInvariant(buffer);

                if (written >= 0)
                {
                    return TryParse(buffer[..written], out value);
                }
            }
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Attempts to parse the supplied string as a <see cref="UriSlug"/>, lower-casing the
    /// input and trimming a single leading or trailing '/'.
    /// </summary>
    public static bool TryParseSanitised(string? s, out UriSlug value)
    {
        return TryParseSanitised(s.AsSpan(), out value);
    }

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> by appending the <paramref name="path"/> to the current path.
    /// A <see cref="Separator"/> is placed between the two paths.
    /// </summary>
    public UriSlug Append(UriSlug path)
    {
        if (_value.IsEmpty)
        {
            return path;
        }

        if (path.IsEmpty)
        {
            return this;
        }

        var combined = new AsciiChar[_value.Length + path.Length + 1];

        _value.AsSpan().CopyTo(combined);
        combined[_value.Length] = Separator;
        path._value.AsSpan().CopyTo(combined.AsSpan(_value.Length + 1));

        return new(combined);
    }

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> by appending <paramref name="path1"/> and <paramref name="path2"/>
    /// to the current slug, separated by <see cref="Separator"/>.
    /// </summary>
    public UriSlug Append(UriSlug path1, UriSlug path2)
    {
        if (_value.IsEmpty)
        {
            return path1.Append(path2);
        }

        if (path1.IsEmpty)
        {
            return Append(path2);
        }

        if (path2.IsEmpty)
        {
            return Append(path1);
        }

        var combined = new AsciiChar[_value.Length + path1.Length + path2.Length + 2];

        _value.AsSpan().CopyTo(combined);
        combined[_value.Length] = Separator;
        path1._value.AsSpan().CopyTo(combined.AsSpan(_value.Length + 1));
        combined[_value.Length + path1.Length + 1] = Separator;
        path2._value.AsSpan().CopyTo(combined.AsSpan(_value.Length + path1.Length + 2));

        return new(combined);
    }

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> by appending <paramref name="path1"/>, <paramref name="path2"/>
    /// and <paramref name="path3"/> to the current slug, separated by <see cref="Separator"/>.
    /// </summary>
    public UriSlug Append(UriSlug path1, UriSlug path2, UriSlug path3)
    {
        if (_value.IsEmpty)
        {
            return path1.Append(path2, path3);
        }

        if (path1.IsEmpty)
        {
            return Append(path2, path3);
        }

        if (path2.IsEmpty)
        {
            return Append(path1, path3);
        }

        if (path3.IsEmpty)
        {
            return Append(path1, path2);
        }

        var combined = new AsciiChar[_value.Length + path1.Length + path2.Length + path3.Length + 3];

        _value.AsSpan().CopyTo(combined);
        combined[_value.Length] = Separator;
        path1._value.AsSpan().CopyTo(combined.AsSpan(_value.Length + 1));
        combined[_value.Length + path1.Length + 1] = Separator;
        path2._value.AsSpan().CopyTo(combined.AsSpan(_value.Length + path1.Length + 2));
        combined[_value.Length + path1.Length + path2.Length + 2] = Separator;
        path3._value.AsSpan().CopyTo(combined.AsSpan(_value.Length + path1.Length + path2.Length + 3));

        return new(combined);
    }

    /// <summary>
    /// Creates a new <see cref="UriSlug"/> by appending the supplied segment string, separated by <see cref="Separator"/>.
    /// </summary>
    public UriSlug AppendSegment(string path)
    {
        return Append(new(path));
    }

    /// <summary>
    /// Returns a value representing the substring from the specified index to the end of the path.
    /// If the resulting substring were to start with a '/', it is removed.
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

        return new(_value.Slice(startIndex, span.Length - startIndex), true);
    }

    /// <summary>
    /// Creates an absolute path by prepending and appending '/' characters to the current path.
    /// </summary>
    public string ToAbsolutePath()
    {
        if (_value.IsEmpty)
        {
            return "/";
        }

        var requiredLength = _value.Length + 2;

        var rented = SpanOwner<AsciiChar>.Empty;

        Span<AsciiChar> buffer = MemoryThresholds.CanStackalloc<AsciiChar>(requiredLength)
            ? stackalloc AsciiChar[requiredLength]
            : (rented = SpanOwner<AsciiChar>.Allocate(requiredLength)).Span;

        using (rented)
        {
            if (rented.Length > 0)
            {
                buffer = buffer[..requiredLength];
            }

            buffer[0] = Separator;
            _value.AsSpan().CopyTo(buffer[1..]);
            buffer[^1] = Separator;

            return Encoding.UTF8.GetString(((ReadOnlySpan<AsciiChar>)buffer).AsBytes());
        }
    }

    /// <summary>
    /// Returns a value representing the substring from the specified index to the end of the path.
    /// If the resulting substring were to start with a '/', it is removed.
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
        return new((AsciiString)uriAsciiPath, skipValidation: false);
    }

    /// <inheritdoc/>
    public bool TryFormat(
        Span<byte> utf8Destination,
        out int bytesWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (utf8Destination.Length >= _value.Length)
        {
            var bytes = ValuesMarshal.AsBytes(_value.AsSpan());
            bytes.CopyTo(utf8Destination);
            bytesWritten = bytes.Length;
            return true;
        }

        bytesWritten = 0;
        return false;
    }

    /// <inheritdoc/>
    public static UriSlug Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
    {
        if (TryParse(utf8Text, provider, out var result))
        {
            return result;
        }

        ThrowHelper.ThrowFormatException($"Cannot parse the value '{Encoding.UTF8.GetString(utf8Text)}' as a {nameof(UriSlug)}");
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
