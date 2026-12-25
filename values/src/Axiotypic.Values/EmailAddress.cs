// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// An ASCII email address subject to the following restrictions.
/// <list type="bullet">
/// <item>Quoted strings are not supported, so <c>"john..doe"@example.org</c> is invalid.</item>
/// <item>Domains must contain one or more periods, so <c>user@localhost</c> is invalid.</item>
/// <item>Each domain label must contain 1 to 63 ASCII letters, digits and hyphens, with no hyphen at either end.</item>
/// <item>Domain literals are not supported, so <c>user@[IPv6:2001:db8::1]</c> is invalid.</item>
/// <item>Domains must contain at least one ASCII letter, so <c>email@123.123.123.123</c> is invalid.</item>
/// <item>Top-level domains are not checked against the registry of assigned domains.</item>
/// <item>The local part can have up to 64 characters, and the domain up to 189.</item>
/// </list>
/// </summary>
/// <remarks>
/// Comparison is case-sensitive, including in the domain: <c>a@example.org</c> and <c>a@Example.org</c> are not equal.
/// </remarks>
[JsonConverter(typeof(JsonStringEmailAddressConverter))]
[StructLayout(LayoutKind.Sequential)]
public readonly record struct EmailAddress
    : IComparable<EmailAddress>,
      ISpanParsable<EmailAddress>,
      ISpanFormattable,
      IEquatable<string>,
      IEquatable<ReadOnlyMemory<char>>,
      IRepeatableHash64
{
    private const string AsciiLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const string AsciiDigits = "0123456789";

    // The atext characters of https://datatracker.ietf.org/doc/html/rfc5322#section-3.2.3, and the dot of a dot-atom.
    private static readonly SearchValues<char> s_dotAtomChars =
        SearchValues.Create(AsciiLetters + AsciiDigits + "!#$%&'*+-/=?^_`{|}~.");

    private static readonly SearchValues<char> s_domainChars = SearchValues.Create(AsciiLetters + AsciiDigits + "-.");

    /// <summary>
    /// The maximum local-part length, in characters, accepted by this type.
    /// </summary>
    public const int MaxLocalPartLength = 64;

    /// <summary>
    /// The maximum domain-part length, in characters, accepted by this type.
    /// </summary>
    public const int MaxDomainPartLength = MaxLength - MaxLocalPartLength - 1;

    /// <summary>
    /// The character that separates the local part from the domain part of an email address.
    /// </summary>
    public const char AtChar = '@';

    /// <summary>
    /// The maximum total address length, in characters, accepted by this type.
    /// </summary>
    public const int MaxLength = 254;

    /// <summary>
    /// An empty <see cref="EmailAddress"/>.
    /// </summary>
    public static readonly EmailAddress Empty;

    private readonly string? _value; // null if empty
    private readonly int _splitIndex;

    private EmailAddress(string email, int splitIndex)
    {
        _value = email;
        _splitIndex = splitIndex;
    }

    /// <summary>
    /// Initializes a new <see cref="EmailAddress"/> after trimming whitespace.
    /// </summary>
    /// <exception cref="ArgumentException">The span is empty or contains only whitespace.</exception>
    /// <exception cref="FormatException">The span does not contain a valid email address.</exception>
    public EmailAddress(ReadOnlySpan<char> email)
    {
        if (email.IsWhiteSpace())
        {
            // The exception that the string constructor gives.
            ArgumentException.ThrowIfNullOrWhiteSpace(string.Empty, nameof(email));
        }

        // Checks the span before it copies it, so long invalid text is never copied.
        this = Parse(email, null);
    }

    /// <summary>
    /// Initializes a new <see cref="EmailAddress"/> by parsing the supplied string after trimming whitespace.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="email"/> is <see langword="null"/>, empty, or whitespace.</exception>
    /// <exception cref="FormatException"><paramref name="email"/> is not a valid email address.</exception>
    public EmailAddress(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        email = email.Trim();

        if (!IsValid(email.AsSpan(), out var splitIndex))
        {
            ThrowHelper.ThrowFormatException($"Invalid {nameof(EmailAddress)} value.");
        }

        _value = email;
        _splitIndex = splitIndex;
    }

    /// <summary>
    /// Gets the length of the email address, in characters.
    /// </summary>
    public int Length => _value?.Length ?? 0;

    /// <summary>
    /// Returns a read-only span over the local part (the portion preceding <see cref="AtChar"/>) of this email address.
    /// </summary>
    public ReadOnlySpan<char> LocalPart()
    {
        return _value is null ? ReadOnlySpan<char>.Empty : _value.AsSpan(0, _splitIndex);
    }

    /// <summary>
    /// Returns a read-only span over the domain part (the portion following <see cref="AtChar"/>) of this email address.
    /// </summary>
    public ReadOnlySpan<char> DomainPart()
    {
        return _value is null ? ReadOnlySpan<char>.Empty : _value.AsSpan(_splitIndex + 1);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the supplied character span is a valid email address according to the rules documented on <see cref="EmailAddress"/>.
    /// </summary>
    public static bool IsValid(ReadOnlySpan<char> email)
    {
        return IsValid(email, out _);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the supplied character span is a valid email address according to the rules documented on <see cref="EmailAddress"/>,
    /// also outputting the index of the <see cref="AtChar"/> separator.
    /// </summary>
    /// <param name="email">The candidate email address.</param>
    /// <param name="splitIndex">When the email is valid, the index of the <see cref="AtChar"/> separator; otherwise unspecified.</param>
    public static bool IsValid(ReadOnlySpan<char> email, out int splitIndex)
    {
        if (email.Length > MaxLength)
        {
            splitIndex = -1;
            return false;
        }

        splitIndex = email.IndexOf(AtChar);

        if (splitIndex is <= 0 or > MaxLocalPartLength)
        {
            return false;
        }

        return IsValidLocalPart(email[..splitIndex]) && IsValidDomainPart(email[(splitIndex + 1)..]);
    }

    // See https://datatracker.ietf.org/doc/html/rfc3696#section-3
    private static bool IsValidLocalPart(ReadOnlySpan<char> localPart)
    {
        // A dot-atom: atext characters and dots, with no dot at either end and no two dots together.
        if (localPart[0] == '.' || localPart[^1] == '.' || localPart.ContainsAnyExcept(s_dotAtomChars))
        {
            return false;
        }

        var remaining = localPart;
        int dotIndex;

        while ((dotIndex = remaining.IndexOf('.')) >= 0)
        {
            // The last character is not a dot, so a character follows every dot.
            if (remaining[dotIndex + 1] == '.')
            {
                return false;
            }

            remaining = remaining[(dotIndex + 2)..];
        }

        return true;
    }

    private static bool IsValidDomainPart(ReadOnlySpan<char> domain)
    {
        // Every label holds only letters, digits and hyphens, so the whole domain holds only those and dots. Of
        // those characters, only the letters lie outside the range from '-' to '9'.
        if (domain.Length > MaxDomainPartLength
            || domain.ContainsAnyExcept(s_domainChars)
            || !domain.ContainsAnyExceptInRange('-', '9'))
        {
            return false;
        }

        var labelCount = 0;
        var remaining = domain;

        while (true)
        {
            var dotIndex = remaining.IndexOf('.');
            var label = dotIndex < 0 ? remaining : remaining[..dotIndex];

            if (label.Length is < 1 or > 63 || label[0] == '-' || label[^1] == '-')
            {
                return false;
            }

            labelCount++;

            if (dotIndex < 0)
            {
                break;
            }

            remaining = remaining[(dotIndex + 1)..];
        }

        // A domain needs two labels, so `fred@example` is invalid.
        return labelCount >= 2;
    }

    /// <summary>
    /// Returns a read-only span over the email address's characters.
    /// </summary>
    public ReadOnlySpan<char> AsSpan()
    {
        return _value.AsSpan();
    }

    /// <inheritdoc/>
    public int CompareTo(EmailAddress other)
    {
        return string.CompareOrdinal(_value, other._value);
    }

    /// <summary>
    /// Determines if the email address contains the specified sequence of characters. Compared
    /// using the <see cref="StringComparison.InvariantCultureIgnoreCase"/> comparison type.
    /// </summary>
    public bool Contains(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Contains(value.AsSpan(), StringComparison.InvariantCultureIgnoreCase);
    }

    /// <summary>
    /// Determines if the email address contains the specified sequence of characters. Compared
    /// using the specified comparison type.
    /// </summary>
    public bool Contains(string value, StringComparison comparisonType)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Contains(value.AsSpan(), comparisonType);
    }

    /// <summary>
    /// Determines if the email address contains the specified sequence of characters. Compared
    /// using the <see cref="StringComparison.InvariantCultureIgnoreCase"/> comparison type.
    /// </summary>
    public bool Contains(ReadOnlySpan<char> value)
    {
        return Contains(value, StringComparison.InvariantCultureIgnoreCase);
    }

    /// <summary>
    /// Determines if the email address contains the specified sequence of characters. Compared
    /// using the specified comparison type.
    /// </summary>
    public bool Contains(ReadOnlySpan<char> value, StringComparison comparisonType)
    {
        return _value.AsSpan().Contains(value, comparisonType);
    }

    /// <inheritdoc/>
    public bool Equals(EmailAddress other)
    {
        return Equals(other._value.AsSpan());
    }

    /// <inheritdoc/>
    public bool Equals(string? other)
    {
        return other is not null && Equals(other.AsSpan());
    }

    /// <inheritdoc/>
    public bool Equals(ReadOnlyMemory<char> other)
    {
        return Equals(other.Span);
    }

    /// <summary>
    /// Determines whether this email address is equal to the supplied character span using ordinal comparison.
    /// </summary>
    public bool Equals(ReadOnlySpan<char> other)
    {
        return _value.AsSpan().SequenceEqual(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return string.GetHashCode(_value, StringComparison.Ordinal);
    }

    /// <summary>
    /// Parses the supplied string as an <see cref="EmailAddress"/>.
    /// </summary>
    public static EmailAddress Parse(string s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static EmailAddress Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<EmailAddress>($"Invalid {nameof(EmailAddress)} value.");
    }

    /// <summary>
    /// Parses the supplied character span as an <see cref="EmailAddress"/>.
    /// </summary>
    public static EmailAddress Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static EmailAddress Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<EmailAddress>($"Invalid {nameof(EmailAddress)} value.");
    }

    /// <summary>
    /// Parses the supplied character span as an <see cref="EmailAddress"/> using the invariant culture.
    /// </summary>
    public static EmailAddress ParseInvariant(ReadOnlySpan<char> s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Attempts to parse the supplied string as an <see cref="EmailAddress"/>.
    /// </summary>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        out EmailAddress result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out EmailAddress result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParseTrimmed(s, s, out result);
    }

    /// <summary>
    /// Attempts to parse the supplied character span as an <see cref="EmailAddress"/>.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> s, out EmailAddress result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out EmailAddress result)
    {
        return TryParseTrimmed(s, null, out result);
    }

    // If s comes from a string, the address keeps that string when there is no whitespace to trim. The text is checked
    // before it is copied, so long invalid text is never copied.
    private static bool TryParseTrimmed(ReadOnlySpan<char> s, string? source, out EmailAddress result)
    {
        s = s.Trim();

        if (s.IsEmpty)
        {
            result = default;
            return true;
        }

        if (IsValid(s, out var splitIndex))
        {
            result = new(source?.Length == s.Length ? source : s.ToString(), splitIndex);
            return true;
        }

        result = default;
        return false;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return _value ?? string.Empty;
    }

    /// <summary>
    /// Attempts to copy the email address into the destination span.
    /// </summary>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, default);
    }

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        if (string.IsNullOrEmpty(_value))
        {
            charsWritten = 0;
            return true;
        }

        if (destination.Length >= _value.Length)
        {
            _value.CopyTo(destination);
            charsWritten = _value.Length;
            return true;
        }

        charsWritten = 0;
        return false;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(_value.AsSpan());
    }

#pragma warning disable CA2225 // Operator overloads have named alternates - explicit conversion operators
    /// <summary>
    /// Explicitly converts a string to an <see cref="EmailAddress"/>.
    /// </summary>
    public static explicit operator EmailAddress(string value)
    {
        return new(value);
    }

    /// <summary>
    /// Explicitly converts an <see cref="EmailAddress"/> to its string representation.
    /// </summary>
    public static explicit operator string(EmailAddress value)
    {
        return value.ToString();
    }

    /// <summary>
    /// Explicitly converts an <see cref="EmailAddress"/> to a <see cref="ReadOnlySpan{T}"/> over its characters.
    /// </summary>
    public static explicit operator ReadOnlySpan<char>(EmailAddress value)
    {
        return value._value;
    }

    /// <summary>
    /// Explicitly converts an <see cref="EmailAddress"/> to a <see cref="ReadOnlyMemory{T}"/> over its characters.
    /// </summary>
    public static explicit operator ReadOnlyMemory<char>(EmailAddress value)
    {
        return value._value.AsMemory();
    }
#pragma warning restore CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts before <paramref name="right"/> using ordinal comparison.
    /// </summary>
    public static bool operator <(EmailAddress left, EmailAddress right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts before or equals <paramref name="right"/> using ordinal comparison.
    /// </summary>
    public static bool operator <=(EmailAddress left, EmailAddress right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts after <paramref name="right"/> using ordinal comparison.
    /// </summary>
    public static bool operator >(EmailAddress left, EmailAddress right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="left"/> sorts after or equals <paramref name="right"/> using ordinal comparison.
    /// </summary>
    public static bool operator >=(EmailAddress left, EmailAddress right)
    {
        return left.CompareTo(right) >= 0;
    }
}
