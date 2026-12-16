// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives.Runtime.Helpers;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values.Text;

/// <summary>
/// Specifies a pattern that can be used to match a string. Can be translated
/// to a SQL LIKE pattern.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <term>?</term>
/// <description>Matches any single character.</description>
/// </item>
/// <item>
/// <term>*</term>
/// <description>Matches any string of zero or more characters.</description>
/// </item>
/// <item>
/// <term>[ ]</term>
/// <description>Any single character within the specified range
/// <c>[a-f]</c> or set <c>[abcdef]</c>. An opening bracket inside a set is
/// literal. The first closing bracket ends the set.</description>
/// </item>
/// <item>
/// <term>[^ ]</term>
/// <description>Any single character not within the specified range
/// <c>[^a-f]</c> or set <c>[^abcdef]</c>.</description>
/// </item>
/// </list>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonStringLikePatternConverter))]
public readonly record struct LikePattern : IEquatable<string>, ISpanParsable<LikePattern>, ISpanFormattable
{
    /// <summary>
    /// The maximum number of characters allowed in a <see cref="LikePattern"/>.
    /// </summary>
    public const int MaxLength = MemoryThresholds.StackallocCharThreshold;

    /// <summary>
    /// An empty <see cref="LikePattern"/>.
    /// </summary>
    public static readonly LikePattern Empty;

    // Null represents Empty.
    private readonly string? _pattern;

    /// <summary>
    /// Initializes a new <see cref="LikePattern"/> from the specified pattern string,
    /// validating that it is no longer than <see cref="MaxLength"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="pattern"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="pattern"/> is invalid.
    /// </exception>
    public LikePattern(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        EnsureIsValid(pattern);
        _pattern = pattern.Length == 0 ? null : pattern;
    }

    /// <summary>
    /// Initializes a new <see cref="LikePattern"/> from the specified pattern characters,
    /// validating that the span is no longer than <see cref="MaxLength"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="pattern"/> is invalid.
    /// </exception>
    public LikePattern(ReadOnlySpan<char> pattern) : this(pattern, true)
    {
    }

    private LikePattern(ReadOnlySpan<char> pattern, bool validate)
    {
        if (validate)
        {
            EnsureIsValid(pattern);
        }

        _pattern = pattern.IsEmpty ? null : pattern.ToString();
    }

    /// <summary>
    /// Throws if <paramref name="pattern"/> is not a valid <see cref="LikePattern"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="pattern"/> is invalid.
    /// </exception>
    public static void EnsureIsValid(ReadOnlySpan<char> pattern)
    {
        if (!IsValid(pattern))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(pattern), $"Invalid {nameof(LikePattern)}: {pattern}");
        }
    }

    /// <summary>
    /// Indicates whether the specified characters represent a valid <see cref="LikePattern"/>.
    /// </summary>
    public static bool IsValid(ReadOnlySpan<char> pattern)
    {
        if (pattern.Length > MaxLength)
        {
            return false;
        }

        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];

            if (c == '\\')
            {
                i++;
                if (i >= pattern.Length)
                {
                    return false;
                }

                continue;
            }

            if (c == '[')
            {
                var remaining = pattern[(i + 1)..];
                var closeRel = remaining.IndexOf(']');
                if (closeRel < 0)
                {
                    return false;
                }

                var set = remaining[..closeRel];
                if (!IsValidCharacterSet(set))
                {
                    return false;
                }

                i += closeRel + 1;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public bool Equals(LikePattern other)
    {
        return string.Equals(_pattern ?? string.Empty, other._pattern ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>
    /// Indicates whether the underlying pattern string is equal to <paramref name="other"/> using ordinal comparison.
    /// </summary>
    public bool Equals(string? other)
    {
        return Equals(other, StringComparison.Ordinal);
    }

    /// <summary>
    /// Indicates whether the underlying pattern string is equal to <paramref name="other"/> using
    /// the specified <paramref name="comparison"/>.
    /// </summary>
    public bool Equals(string? other, StringComparison comparison)
    {
        return other is not null &&
            ((_pattern is null && other.Length == 0) || string.Equals(_pattern, other, comparison));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return (_pattern ?? string.Empty).GetHashCode(StringComparison.Ordinal);
    }

    /// <summary>
    /// Attempts to parse the specified characters as a <see cref="LikePattern"/>.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> s, out LikePattern result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out LikePattern result)
    {
        if (s.IsEmpty)
        {
            result = default;
            return true;
        }

        if (!IsValid(s))
        {
            result = default;
            return false;
        }

        result = new(s, validate: false);
        return true;
    }

    /// <summary>
    /// Parses the specified characters as a <see cref="LikePattern"/>.
    /// </summary>
    /// <exception cref="FormatException">Thrown when <paramref name="s"/> is not a valid <see cref="LikePattern"/>.</exception>
    public static LikePattern Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static LikePattern Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<LikePattern>($"Could not parse {nameof(LikePattern)} with value: {s}");
    }

    /// <summary>
    /// Attempts to parse the specified string as a <see cref="LikePattern"/>.
    /// </summary>
    public static bool TryParse(string? s, out LikePattern result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(string? s, IFormatProvider? provider, out LikePattern result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Parses the specified string as a <see cref="LikePattern"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">Thrown when <paramref name="s"/> is not a valid <see cref="LikePattern"/>.</exception>
    public static LikePattern Parse(string s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static LikePattern Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        var span = _pattern.AsSpan();

        if (destination.Length < span.Length)
        {
            charsWritten = 0;
            return false;
        }

        span.CopyTo(destination);
        charsWritten = span.Length;

        return true;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return _pattern ?? string.Empty;
    }

    /// <summary>
    /// Indicates if the specified value matches the pattern.
    /// </summary>
    /// <returns><see langword="true"/> if the specified value matches the pattern; otherwise, <see langword="false"/>.</returns>
    /// <remarks>This method performs an ordinal comparison.</remarks>
    public bool IsMatch(string value)
    {
        return IsMatch(value, StringComparison.Ordinal);
    }

    /// <summary>
    /// Indicates if the specified value matches the pattern.
    /// </summary>
    /// <returns><see langword="true"/> if the specified value matches the pattern; otherwise, <see langword="false"/>.</returns>
    public bool IsMatch(string value, StringComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(value);

        // Validate comparison enum eagerly using StringComparer.FromComparison.
        _ = StringComparer.FromComparison(comparison);

        var patternToMatch = _pattern ?? string.Empty;
        var patternIndex = 0;
        var valueIndex = 0;
        var asteriskPatternIndex = -1;
        var asteriskValueIndex = -1;

        while (valueIndex < value.Length)
        {
            if (patternIndex < patternToMatch.Length && patternToMatch[patternIndex] == '*')
            {
                asteriskPatternIndex = patternIndex++;
                asteriskValueIndex = valueIndex;
                continue;
            }

            var nextPatternIndex = patternIndex;
            var nextValueIndex = valueIndex;

            if (TryMatchToken(
                    ref nextPatternIndex,
                    ref nextValueIndex,
                    patternToMatch,
                    value,
                    comparison))
            {
                patternIndex = nextPatternIndex;
                valueIndex = nextValueIndex;
                continue;
            }

            if (asteriskPatternIndex < 0)
            {
                return false;
            }

            // The token following the most recent `*` did not lead to a complete match. Let that
            // `*` consume one more character and try the remainder of the pattern again. Retaining
            // this backtracking point is necessary when the next literal occurs more than once in
            // the value (for example, `*Editors` against `Editors Editors`).
            patternIndex = asteriskPatternIndex + 1;
            valueIndex = ++asteriskValueIndex;
        }

        while (patternIndex < patternToMatch.Length && patternToMatch[patternIndex] == '*')
        {
            patternIndex++;
        }

        return patternIndex >= patternToMatch.Length;
    }

    private static bool TryMatchToken(
        ref int patternIndex,
        ref int valueIndex,
        string patternToMatch,
        string value,
        StringComparison comparison)
    {
        if (patternIndex >= patternToMatch.Length || valueIndex >= value.Length)
        {
            return false;
        }

        var patternChar = patternToMatch[patternIndex];

        switch (patternChar)
        {
            case '?':
                patternIndex++;
                valueIndex++;
                return true;

            case '[':
                return TryMatchSet(
                    ref patternIndex,
                    ref valueIndex,
                    patternToMatch,
                    value,
                    comparison);

            case '\\':
                patternIndex++;

                if (patternIndex >= patternToMatch.Length)
                {
                    return false;
                }

                patternChar = patternToMatch[patternIndex];
                break;

            default:
                break;
        }

        if (!System.MemoryExtensions.Equals([patternChar], [value[valueIndex]], comparison))
        {
            return false;
        }

        patternIndex++;
        valueIndex++;
        return true;
    }

    private static bool IsValidCharacterSet(ReadOnlySpan<char> set)
    {
        if (set.IsEmpty)
        {
            return false;
        }

        var body = set[0] == '^' ? set[1..] : set;
        if (body.IsEmpty)
        {
            return false;
        }

        var idx = 0;
        while (idx < body.Length)
        {
            if (idx + 2 < body.Length && body[idx] != '-' && body[idx + 1] == '-')
            {
                var rangeStart = body[idx];
                var rangeEnd = body[idx + 2];

                if (rangeStart > rangeEnd || !char.IsAscii(rangeStart) || !char.IsAscii(rangeEnd))
                {
                    return false;
                }

                idx += 3;
            }
            else
            {
                idx++;
            }
        }

        return true;
    }

    private static bool TryMatchSet(
        ref int patternIndex,
        ref int valueIndex,
        string patternToMatch,
        string value,
        StringComparison comparison)
    {
        Debug.Assert(patternToMatch[patternIndex] == '[');

        var openContentIndex = patternIndex + 1;

        if (openContentIndex >= patternToMatch.Length)
        {
            // '[' at end of patternToMatch matches nothing
            return false;
        }

        var closeOffset = patternToMatch.AsSpan(openContentIndex).IndexOf(']');
        if (closeOffset < 0)
        {
            // Unclosed '[' matches nothing
            return false;
        }

        var set = patternToMatch.AsSpan(openContentIndex, closeOffset);
        if (set.IsEmpty)
        {
            throw new FormatException("Range contains no characters");
        }

        var negated = set[0] == '^';
        var body = negated ? set[1..] : set;
        if (body.IsEmpty)
        {
            throw new FormatException("Range contains no characters");
        }

        var v = value[valueIndex];
        var inSet = false;
        var idx = 0;

        while (idx < body.Length)
        {
            if (idx + 2 < body.Length && body[idx] != '-' && body[idx + 1] == '-')
            {
                var rangeStart = body[idx];
                var rangeEnd = body[idx + 2];

                if (rangeStart > rangeEnd)
                {
                    throw new FormatException($"The specified range ('[{rangeStart}-{rangeEnd}']) is invalid.");
                }

                if (!(char.IsAscii(rangeStart) && char.IsAscii(rangeEnd)))
                {
                    throw new FormatException($"Only ASCII ranges are supported by {nameof(LikePattern)}");
                }

                if (!inSet && IsCharInRange(v, rangeStart, rangeEnd, comparison))
                {
                    inSet = true;
                }

                idx += 3;
            }
            else
            {
                if (!inSet && System.MemoryExtensions.Equals([body[idx]], [v], comparison))
                {
                    inSet = true;
                }

                idx++;
            }
        }

        if (negated ? inSet : !inSet)
        {
            return false;
        }

        patternIndex = openContentIndex + closeOffset + 1;
        valueIndex++;
        return true;
    }

    private static bool IsCharInRange(char value, char rangeStart, char rangeEnd, StringComparison comparison)
    {
        if (value >= rangeStart && value <= rangeEnd)
        {
            return true;
        }

        if (comparison is StringComparison.OrdinalIgnoreCase
            or StringComparison.InvariantCultureIgnoreCase
            or StringComparison.CurrentCultureIgnoreCase)
        {
            var upper = char.ToUpperInvariant(value);
            if (upper >= rangeStart && upper <= rangeEnd)
            {
                return true;
            }

            var lower = char.ToLowerInvariant(value);
            if (lower >= rangeStart && lower <= rangeEnd)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns a SQL Server <c>LIKE</c> pattern, mapping <c>*</c> to <c>%</c>, <c>?</c> to <c>_</c>,
    /// escaping the SQL wildcards <c>%</c> and <c>_</c> as character classes, and translating escape sequences
    /// (<c>\*</c>, <c>\?</c>) to their literal characters or character classes as appropriate.
    /// </summary>
    /// <remarks>Pass the result as a query parameter. Matching depends on the database collation.</remarks>
    public string ToSqlLikePattern()
    {
        if (_pattern is null)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(_pattern.Length + 2);
        var isEscaped = false;
        var inBrackets = false;

        for (var i = 0; i < _pattern.Length; i++)
        {
            var current = _pattern[i];

            if (inBrackets)
            {
                if (current == ']')
                {
                    inBrackets = false;
                }

                _ = builder.Append(current);
                continue;
            }

            if (isEscaped)
            {
                isEscaped = false;

                if (IsWildcard(current))
                {
                    _ = builder.Append(CultureInfo.InvariantCulture, $"[{current}]");
                    continue;
                }

                // An escaped asterisk stays literal.
                _ = builder.Append(current);
                continue;
            }

            if (current == '\\')
            {
                isEscaped = true;
                continue;
            }

            if (current == '[')
            {
                inBrackets = true;
                _ = builder.Append('[');
                continue;
            }

            _ = current switch
            {
                '*' => builder.Append('%'),
                '?' => builder.Append('_'),
                '%' or '_' => builder.Append('[').Append(current).Append(']'),
                _ => builder.Append(current)
            };
        }

        if (isEscaped)
        {
            _ = builder.Append('\\');
        }

        return builder.ToString();
    }

    private static bool IsWildcard(char c)
    {
        // Note: `]` does not need to be escaped, so it is not included here
        return c is '%' or '_' or '[';
    }

    /// <summary>
    /// Returns the underlying pattern string.
    /// </summary>
    public static explicit operator string(LikePattern pattern)
    {
        return pattern.ToString();
    }
}
