// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// Up to 32 characters after trimming whitespace. Blank text gives <see cref="Empty"/>.
/// </summary>
/// <remarks>Codes can share a cached string. Avoid using this type for secrets.</remarks>
[JsonConverter(typeof(JsonStringCodeConverter))]
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Code
    : IComparable<Code>,
      ISpanFormattable,
      ISpanParsable<Code>,
      IEquatable<Code>,
      IRepeatableHash64
{
    /// <summary>
    /// The maximum number of characters permitted in a <see cref="Code"/>.
    /// </summary>
    public const int MaxLength = 32;

    /// <summary>
    /// An empty <see cref="Code"/>.
    /// </summary>
    public static readonly Code Empty;

    /// <summary>
    /// Gets a value indicating whether the value is <see cref="Empty"/>.
    /// </summary>
    public bool IsEmpty => _code is null;

    private readonly string? _code;

    // The last text read into each slot, so that repeated codes share memory. MaxLength limits what it can hold.
    // Threads share it without a lock, and a race only makes another copy.
    private static readonly string?[] s_recent = new string?[512];

    /// <summary>
    /// Initializes a new <see cref="Code"/> from the supplied string, after trimming whitespace.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="code"/> exceeds <see cref="MaxLength"/> characters after trimming.</exception>
    public Code(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        if (!TryParse(code, null, out var result))
        {
            ThrowHelper.ThrowFormatException(
                $"The maximum length of a {nameof(Code)} is {MaxLength} characters.");
        }

        this = result;
    }

    // The code is valid and nonempty. Keep the source string only if trimming left it intact.
    private Code(ReadOnlySpan<char> code, string? source)
    {
        ref var slot = ref s_recent[(uint)string.GetHashCode(code, StringComparison.Ordinal) % (uint)s_recent.Length];
        var text = slot;
        if (text is null || !code.SequenceEqual(text))
        {
            text = source?.Length == code.Length ? source : code.ToString();
            slot = text;
        }

        _code = text;
    }

    /// <summary>
    /// Returns a read-only span over the underlying characters.
    /// </summary>
    public ReadOnlySpan<char> AsSpan()
    {
        return _code.AsSpan();
    }

    /// <summary>
    /// Returns a read-only memory region over the underlying characters.
    /// </summary>
    public ReadOnlyMemory<char> AsMemory()
    {
        return _code.AsMemory();
    }

    /// <inheritdoc/>
    public int CompareTo(Code other)
    {
        return CompareTo(other, StringComparison.Ordinal);
    }

    /// <summary>
    /// Compares this code with another using the specified <see cref="StringComparison"/>.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="comparison"/> is not a valid comparison.</exception>
    public int CompareTo(Code other, StringComparison comparison)
    {
        return _code.AsSpan().CompareTo(other._code, comparison);
    }

    /// <summary>
    /// Compares this code with another using ordinal comparison.
    /// </summary>
    public int CompareOrdinal(Code other)
    {
        return string.CompareOrdinal(_code, other._code);
    }

    /// <summary>
    /// Compares this code with another using ordinal, case-insensitive comparison.
    /// </summary>
    public int CompareOrdinalIgnoreCase(Code other)
    {
        return CompareTo(other, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return string.GetHashCode(_code, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public bool Equals(Code other)
    {
        return Equals(other._code.AsSpan());
    }

    /// <summary>
    /// Determines whether this code is equal to another using the specified <see cref="StringComparison"/>.
    /// </summary>
    public bool Equals(Code other, StringComparison comparison)
    {
        return _code.AsSpan().Equals(other._code, comparison);
    }

    /// <summary>
    /// Determines whether this code is equal to the supplied string using ordinal comparison of its characters.
    /// </summary>
    public bool Equals(string? other)
    {
        return other != null && Equals(other.AsSpan());
    }

    /// <summary>
    /// Determines whether this code is equal to the supplied string using the specified <see cref="StringComparison"/>.
    /// </summary>
    public bool Equals(string? other, StringComparison comparison)
    {
        return other != null
               && _code.AsSpan().Equals(other, comparison);
    }

    /// <summary>
    /// Determines whether this code is equal to the supplied character memory region using ordinal comparison.
    /// </summary>
    public bool Equals(ReadOnlyMemory<char> other)
    {
        return Equals(other.Span);
    }

    /// <summary>
    /// Determines whether this code is equal to the supplied character span using ordinal comparison.
    /// </summary>
    public bool Equals(ReadOnlySpan<char> other)
    {
        return _code.AsSpan().SequenceEqual(other);
    }

    /// <summary>
    /// Explicitly converts a string to a <see cref="Code"/>.
    /// </summary>
    public static explicit operator Code(string code)
    {
        return FromString(code);
    }

    /// <summary>
    /// Creates a <see cref="Code"/> from the supplied string.
    /// </summary>
    public static Code FromString(string code)
    {
        return new(code);
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Explicitly converts a <see cref="short"/> to a <see cref="Code"/> using its invariant string representation.
    /// </summary>
    public static explicit operator Code(short code)
    {
        return FromNumber(code);
    }

    /// <summary>
    /// Explicitly converts an <see cref="int"/> to a <see cref="Code"/> using its invariant string representation.
    /// </summary>
    public static explicit operator Code(int code)
    {
        return FromNumber(code);
    }

    /// <summary>
    /// Explicitly converts a <see cref="long"/> to a <see cref="Code"/> using its invariant string representation.
    /// </summary>
    public static explicit operator Code(long code)
    {
        return FromNumber(code);
    }

    /// <summary>
    /// Explicitly converts a <see cref="ushort"/> to a <see cref="Code"/> using its invariant string representation.
    /// </summary>
    public static explicit operator Code(ushort code)
    {
        return FromNumber(code);
    }

    /// <summary>
    /// Explicitly converts a <see cref="uint"/> to a <see cref="Code"/> using its invariant string representation.
    /// </summary>
    public static explicit operator Code(uint code)
    {
        return FromNumber(code);
    }

    /// <summary>
    /// Explicitly converts a <see cref="ulong"/> to a <see cref="Code"/> using its invariant string representation.
    /// </summary>
    public static explicit operator Code(ulong code)
    {
        return FromNumber(code);
    }

#pragma warning restore CA2225 // Operator overloads have named alternates

    private static Code FromNumber<T>(T code) where T : ISpanFormattable
    {
        Span<char> span = stackalloc char[MaxLength];

        return code.TryFormat(span, out var charsWritten, null, CultureInfo.InvariantCulture)
            ? new(span[..charsWritten], null)
            : ThrowHelper.ThrowFormatException<Code>(
                $"The maximum length of a {nameof(Code)} is {MaxLength} characters");
    }

    /// <summary>
    /// Explicitly converts a <see cref="Code"/> to its string representation.
    /// </summary>
    public static explicit operator string(Code code)
    {
        return code.ToString();
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Explicitly converts a <see cref="Code"/> to a <see cref="ReadOnlyMemory{T}"/> over its characters.
    /// </summary>
    public static explicit operator ReadOnlyMemory<char>(Code code)
    {
        return code._code.AsMemory();
    }

    /// <summary>
    /// Explicitly converts a <see cref="Code"/> to a <see cref="ReadOnlySpan{T}"/> over its characters.
    /// </summary>
    public static explicit operator ReadOnlySpan<char>(Code code)
    {
        return code._code;
    }

#pragma warning restore CA2225 // Operator overloads have named alternates

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <summary>
    /// Returns the characters of the code, whatever the format and provider.
    /// </summary>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return _code ?? string.Empty;
    }

    /// <summary>
    /// Tries to copy the characters of the code into <paramref name="destination"/>.
    /// </summary>
    /// <returns><see langword="true"/> if the characters fit; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, null);
    }

    /// <summary>
    /// Tries to copy the characters of the code into <paramref name="destination"/>, whatever the format and provider.
    /// </summary>
    /// <returns><see langword="true"/> if the characters fit; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        var span = _code.AsSpan();
        if (span.TryCopyTo(destination))
        {
            charsWritten = span.Length;
            return true;
        }

        charsWritten = 0;
        return false;
    }

    /// <summary>
    /// Parses a string into a <see cref="Code"/>, after trimming whitespace. Blank text gives <see cref="Empty"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> exceeds <see cref="MaxLength"/> characters after trimming.</exception>
    public static Code Parse(string s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static Code Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<Code>($"Could not parse {nameof(Code)}");
    }

    /// <summary>
    /// Attempts to parse a string into a <see cref="Code"/>, after trimming whitespace. Blank text gives
    /// <see cref="Empty"/> and <see langword="null"/> is refused.
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? s, out Code result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Code result)
    {
        if (s is null)
        {
            result = Empty;
            return false;
        }

        return TryParseTrimmed(s, s, out result);
    }

    /// <summary>
    /// Parses a span of characters into a <see cref="Code"/>, after trimming whitespace. Blank text gives
    /// <see cref="Empty"/>.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="s"/> exceeds <see cref="MaxLength"/> characters after trimming.</exception>
    public static Code Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static Code Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<Code>($"Could not parse {nameof(Code)}");
    }

    /// <summary>
    /// Attempts to parse a span of characters into a <see cref="Code"/>, after trimming whitespace. Blank text gives
    /// <see cref="Empty"/>.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> s, out Code result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Code result)
    {
        return TryParseTrimmed(s, null, out result);
    }

    private static bool TryParseTrimmed(ReadOnlySpan<char> s, string? source, out Code result)
    {
        s = s.Trim();

        if (s.IsEmpty)
        {
            result = Empty;
            return true;
        }

        if (s.Length > MaxLength)
        {
            result = default;
            return false;
        }

        result = new(s, source);
        return true;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(_code.AsSpan());
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts before <paramref name="right"/> using ordinal comparison.
    /// </summary>
    public static bool operator <(Code left, Code right)
    {
        return left.CompareTo(right, StringComparison.Ordinal) < 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts before or equals <paramref name="right"/> using ordinal comparison.
    /// </summary>
    public static bool operator <=(Code left, Code right)
    {
        return left.CompareTo(right, StringComparison.Ordinal) <= 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts after <paramref name="right"/> using ordinal comparison.
    /// </summary>
    public static bool operator >(Code left, Code right)
    {
        return left.CompareTo(right, StringComparison.Ordinal) > 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts after or equals <paramref name="right"/> using ordinal comparison.
    /// </summary>
    public static bool operator >=(Code left, Code right)
    {
        return left.CompareTo(right, StringComparison.Ordinal) >= 0;
    }
}
