// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Notifications.Text.Json.Serialization;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Notifications;

/// <summary>
/// A short alphanumeric identifier for a diagnostic, consisting of 3 or 4 upper case ASCII
/// letters followed by 6 to 8 ASCII digits (for example, <c>ABC123456</c>).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonStringDiagnosticCodeConverter))]
public readonly struct DiagnosticCode
    : IComparable<DiagnosticCode>,
      IEquatable<DiagnosticCode>,
      ISpanParsable<DiagnosticCode>,
      ISpanFormattable
{
    /// <summary>
    /// The maximum number of characters in the alphabetic prefix portion of a code.
    /// </summary>
    public const int MaxPrefixLength = 4;

    /// <summary>
    /// The minimum number of characters in the alphabetic prefix portion of a code.
    /// </summary>
    public const int MinPrefixLength = 3;

    /// <summary>
    /// The maximum number of digits in the numeric portion of a code.
    /// </summary>
    public const int MaxDigitsLength = 8;

    /// <summary>
    /// The minimum number of digits in the numeric portion of a code.
    /// </summary>
    public const int MinDigitsLength = 6;

    /// <summary>
    /// The maximum length of a <see cref="DiagnosticCode"/>.
    /// </summary>
    public const int MaxLength = MaxPrefixLength + MaxDigitsLength;

    /// <summary>
    /// The minimum length of a <see cref="DiagnosticCode"/>.
    /// </summary>
    public const int MinLength = MinPrefixLength + MinDigitsLength;

    /// <summary>
    /// An empty (default) <see cref="DiagnosticCode"/>.
    /// </summary>
    public static readonly DiagnosticCode Empty;

    /// <remarks>
    /// <c>null</c> if <see cref="Empty"/>.
    /// </remarks>
    private readonly string? _code;

    private static readonly StringPool s_pool = new(512);

    /// <summary>
    /// Initialises a <see cref="DiagnosticCode"/> from a string.
    /// </summary>
    /// <param name="code">The diagnostic code.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="code"/> is longer than
    /// <see cref="MaxLength"/> or shorter than <see cref="MinLength"/> or if <paramref name="code"/>
    /// does not start with 3 or 4 upper case ASCII characters and then 6-8 ASCII digits.</exception>
    /// <remarks>
    /// Reuses an interned string with the same contents when available; otherwise uses the shared string pool.
    /// </remarks>
    public DiagnosticCode(string code) : this(code, false)
    {
    }

    /// <summary>
    /// Initialises a <see cref="DiagnosticCode"/> from a span of characters.
    /// </summary>
    /// <param name="code">The diagnostic code.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="code"/> is longer than
    /// <see cref="MaxLength"/> or shorter than <see cref="MinLength"/> or if <paramref name="code"/>
    /// does not start with 3 or 4 upper case ASCII characters and then 6-8 ASCII digits.</exception>
    /// <remarks>
    /// If the same span of characters is already pooled, then no new copy is made. Otherwise a copy of
    /// the characters is made and pooled.
    /// </remarks>
    public DiagnosticCode(ReadOnlySpan<char> code) : this(code, false)
    {
    }

    private DiagnosticCode(string code, bool skipChecks)
    {
        ArgumentNullException.ThrowIfNull(code);

        if (!skipChecks)
        {
            EnsureValidCode(code);
        }

        _code = string.IsInterned(code) ?? s_pool.GetOrAdd(code);
    }

    private DiagnosticCode(ReadOnlySpan<char> code, bool skipChecks)
    {
        if (!skipChecks)
        {
            EnsureValidCode(code);
        }

        _code = s_pool.GetOrAdd(code);
    }

    /// <summary>
    /// Determines whether the specified span of characters is a valid <see cref="DiagnosticCode"/>.
    /// </summary>
    public static bool IsValid(ReadOnlySpan<char> code)
    {
        return !(code.IsEmpty || code.Length > MaxLength || code.Length < MinLength)
            && char.IsAsciiLetterUpper(code[0])
            && char.IsAsciiLetterUpper(code[1])
            && char.IsAsciiLetterUpper(code[2])
            && ((char.IsAsciiLetterUpper(code[3]) && code.Length >= MaxPrefixLength + MinDigitsLength)
                || (char.IsAsciiDigit(code[3]) && code.Length <= MinPrefixLength + MaxDigitsLength))
            && !code[4..].ContainsAnyExceptInRange('0', '9');
    }

    private static void EnsureValidCode(ReadOnlySpan<char> code)
    {
        if (!IsValid(code))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(code), $"Invalid {nameof(DiagnosticCode)} value.");
        }
    }

    /// <summary>
    /// Gets the number of characters in the code.
    /// </summary>
    public int Length => _code?.Length ?? 0;

    /// <summary>
    /// Returns a read-only span over the underlying characters of the code.
    /// </summary>
    public ReadOnlySpan<char> AsSpan()
    {
        return _code.AsSpan();
    }

    /// <inheritdoc/>
    public int CompareTo(DiagnosticCode other)
    {
        return StringComparer.Ordinal.Compare(_code, other._code);
    }

    /// <summary>
    /// Determines whether two <see cref="DiagnosticCode"/> values represent the same code.
    /// </summary>
    public static bool Equals(DiagnosticCode a, DiagnosticCode b)
    {
        return Equals(a, b._code.AsSpan());
    }

    /// <summary>
    /// Determines whether the specified <see cref="DiagnosticCode"/> equals the specified string. A null string
    /// equals an empty code.
    /// </summary>
    public static bool Equals(DiagnosticCode a, string? b)
    {
        return Equals(a, b.AsSpan());
    }

    /// <summary>
    /// Determines whether the specified <see cref="DiagnosticCode"/> equals the specified span of characters.
    /// </summary>
    public static bool Equals(DiagnosticCode a, ReadOnlySpan<char> b)
    {
        return a._code.AsSpan().SequenceEqual(b);
    }

    /// <inheritdoc/>
    public bool Equals(DiagnosticCode other)
    {
        return Equals(this, other);
    }

    /// <summary>
    /// Determines whether this code equals the specified string. A null string equals an empty code.
    /// </summary>
    public bool Equals(string? other)
    {
        return Equals(this, other);
    }

    /// <summary>
    /// Determines whether this code equals the specified span of characters.
    /// </summary>
    public bool Equals(ReadOnlySpan<char> other)
    {
        return Equals(this, other);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is DiagnosticCode other && Equals(other);
    }

    /// <summary>
    /// Determines whether two <see cref="DiagnosticCode"/> values are equal.
    /// </summary>
    public static bool operator ==(DiagnosticCode left, DiagnosticCode right)
    {
        return Equals(left, right);
    }

    /// <summary>
    /// Determines whether two <see cref="DiagnosticCode"/> values are not equal.
    /// </summary>
    public static bool operator !=(DiagnosticCode left, DiagnosticCode right)
    {
        return !(left == right);
    }

    /// <summary>
    /// Determines whether the specified <see cref="DiagnosticCode"/> is equal to the specified string. A null
    /// string equals an empty code.
    /// </summary>
    /// <remarks>
    /// The compiler also chooses this operator for <c>code == default</c>.
    /// </remarks>
    public static bool operator ==(DiagnosticCode left, string? right)
    {
        return left.Equals(right);
    }

    /// <summary>
    /// Determines whether the specified <see cref="DiagnosticCode"/> is not equal to the specified string.
    /// </summary>
    public static bool operator !=(DiagnosticCode left, string? right)
    {
        return !(left == right);
    }

    /// <summary>
    /// Determines whether the specified string is equal to the specified <see cref="DiagnosticCode"/>. A null
    /// string equals an empty code.
    /// </summary>
    public static bool operator ==(string? left, DiagnosticCode right)
    {
        return right.Equals(left);
    }

    /// <summary>
    /// Determines whether the specified string is not equal to the specified <see cref="DiagnosticCode"/>.
    /// </summary>
    public static bool operator !=(string? left, DiagnosticCode right)
    {
        return !(left == right);
    }

    /// <summary>
    /// Determines whether a nullable <see cref="DiagnosticCode"/> is equal to the specified string. A null string
    /// equals only a null code.
    /// </summary>
    public static bool operator ==(DiagnosticCode? left, string? right)
    {
        return left is { } code ? right is not null && code.Equals(right) : right is null;
    }

    /// <summary>
    /// Determines whether a nullable <see cref="DiagnosticCode"/> is not equal to the specified string.
    /// </summary>
    public static bool operator !=(DiagnosticCode? left, string? right)
    {
        return !(left == right);
    }

    /// <summary>
    /// Determines whether the specified string is equal to a nullable <see cref="DiagnosticCode"/>. A null string
    /// equals only a null code.
    /// </summary>
    public static bool operator ==(string? left, DiagnosticCode? right)
    {
        return right == left;
    }

    /// <summary>
    /// Determines whether the specified string is not equal to a nullable <see cref="DiagnosticCode"/>.
    /// </summary>
    public static bool operator !=(string? left, DiagnosticCode? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return string.GetHashCode(_code.AsSpan(), StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return _code ?? string.Empty;
    }

    /// <inheritdoc/>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (_code is null)
        {
            charsWritten = 0;
            return true;
        }

        if (_code.TryCopyTo(destination))
        {
            charsWritten = _code.Length;
            return true;
        }

        charsWritten = 0;
        return false;
    }

    /// <summary>
    /// Parses a string into a <see cref="DiagnosticCode"/>.
    /// </summary>
    public static DiagnosticCode Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses a string into a <see cref="DiagnosticCode"/> using <see cref="CultureInfo.InvariantCulture"/>.
    /// </summary>
    public static DiagnosticCode ParseInvariant(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static DiagnosticCode Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Parses a span of characters into a <see cref="DiagnosticCode"/>.
    /// </summary>
    public static DiagnosticCode Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses a span of characters into a <see cref="DiagnosticCode"/> using
    /// <see cref="CultureInfo.InvariantCulture"/>.
    /// </summary>
    public static DiagnosticCode ParseInvariant(ReadOnlySpan<char> s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static DiagnosticCode Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<DiagnosticCode>($"Invalid {nameof(DiagnosticCode)} value.");
    }

    /// <summary>
    /// Attempts to parse the specified string into a <see cref="DiagnosticCode"/>.
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? s, out DiagnosticCode result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out DiagnosticCode result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Attempts to parse the specified span of characters into a <see cref="DiagnosticCode"/>.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> s, out DiagnosticCode result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out DiagnosticCode result)
    {
        if (IsValid(s))
        {
            result = new(s, skipChecks: true);
            return true;
        }

        result = Empty;
        return false;
    }

    /// <summary>
    /// Explicitly converts the specified <see cref="DiagnosticCode"/> to its string representation.
    /// </summary>
    /// <remarks>
    /// Implicit conversions in both directions would make comparisons with a nullable code ambiguous.
    /// </remarks>
    public static explicit operator string(DiagnosticCode code)
    {
        return code.ToString();
    }

    /// <summary>
    /// Implicitly converts the specified string to a <see cref="DiagnosticCode"/>.
    /// </summary>
    public static implicit operator DiagnosticCode(string code)
    {
        return FromString(code);
    }

    /// <summary>
    /// Creates a <see cref="DiagnosticCode"/> from the specified string.
    /// </summary>
    public static DiagnosticCode FromString(string code)
    {
        return new(code);
    }

    /// <summary>
    /// Determines whether one <see cref="DiagnosticCode"/> orders before another.
    /// </summary>
    public static bool operator <(DiagnosticCode left, DiagnosticCode right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>
    /// Determines whether one <see cref="DiagnosticCode"/> orders before or is equal to another.
    /// </summary>
    public static bool operator <=(DiagnosticCode left, DiagnosticCode right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>
    /// Determines whether one <see cref="DiagnosticCode"/> orders after another.
    /// </summary>
    public static bool operator >(DiagnosticCode left, DiagnosticCode right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>
    /// Determines whether one <see cref="DiagnosticCode"/> orders after or is equal to another.
    /// </summary>
    public static bool operator >=(DiagnosticCode left, DiagnosticCode right)
    {
        return left.CompareTo(right) >= 0;
    }
}
