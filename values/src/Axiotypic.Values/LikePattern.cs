// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// A wildcard pattern that matches a whole string and can be translated to SQL Server <c>LIKE</c>.
/// </summary>
/// <remarks>
/// Matching treats each UTF-16 code unit as one character, so a surrogate pair takes two <c>?</c> wildcards.
/// Comparisons apply to individual characters. Ranges always use ASCII order and ignore case only for ASCII letters.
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
/// <c>[a-f]</c> or set <c>[abcdef]</c>. Both ends of a range must be ASCII. An opening bracket
/// inside a set is literal. The first closing bracket ends the set.</description>
/// </item>
/// <item>
/// <term>[^ ]</term>
/// <description>Any single character not within the specified range
/// <c>[^a-f]</c> or set <c>[^abcdef]</c>.</description>
/// </item>
/// <item>
/// <term>\</term>
/// <description>Makes the next character literal, as in <c>\*</c>. Inside a set it is an ordinary
/// character.</description>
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
    public const int MaxLength = 256;

    /// <summary>
    /// An empty <see cref="LikePattern"/>.
    /// </summary>
    public static readonly LikePattern Empty;

    /// <summary>
    /// Gets a value indicating whether the value is <see cref="Empty"/>.
    /// </summary>
    public bool IsEmpty => _pattern is null;

    // A search that ignores case costs more to start than a comparison at each of a few positions.
    private const int MinPositionsForIgnoreCaseSearch = 8;

    // Null represents Empty.
    private readonly string? _pattern;

    /// <summary>
    /// Checks the syntax and length of the pattern and keeps the supplied string.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="pattern"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="pattern"/> is invalid.
    /// </exception>
    public LikePattern(string pattern) : this(pattern, true)
    {
    }

    /// <summary>
    /// Checks the syntax and length of the pattern and copies the supplied characters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="pattern"/> is invalid.
    /// </exception>
    public LikePattern(ReadOnlySpan<char> pattern)
    {
        EnsureIsValid(pattern);
        _pattern = pattern.IsEmpty ? null : pattern.ToString();
    }

    private LikePattern(string pattern, bool validate)
    {
        ArgumentNullException.ThrowIfNull(pattern);

        if (validate)
        {
            EnsureIsValid(pattern);
        }

        _pattern = pattern.Length == 0 ? null : pattern;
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
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(pattern), $"Invalid {nameof(LikePattern)} value.");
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
    /// <exception cref="ArgumentException"><paramref name="comparison"/> is not a valid comparison.</exception>
    public bool Equals(string? other, StringComparison comparison)
    {
        return string.Equals(_pattern ?? string.Empty, other, comparison);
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

        result = new(s.ToString(), validate: false);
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
            : ThrowHelper.ThrowFormatException<LikePattern>($"Invalid {nameof(LikePattern)} value.");
    }

    /// <summary>
    /// Attempts to parse the specified string as a <see cref="LikePattern"/>.
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? s, out LikePattern result)
    {
        return TryParse(s, null, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out LikePattern result)
    {
        if (s is null || !IsValid(s))
        {
            result = default;
            return false;
        }

        result = new(s, validate: false);
        return true;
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
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<LikePattern>($"Invalid {nameof(LikePattern)} value.");
    }

    /// <summary>
    /// Tries to copy the characters of the pattern into <paramref name="destination"/>.
    /// </summary>
    /// <returns><see langword="true"/> if the characters fit; otherwise, <see langword="false"/>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, null);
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
    /// <remarks>
    /// This method performs an ordinal comparison. See <see cref="IsMatch(string, StringComparison)"/> for its cost.
    /// </remarks>
    public bool IsMatch(string value)
    {
        return IsMatch(value, StringComparison.Ordinal);
    }

    /// <summary>
    /// Indicates if the specified value matches the pattern.
    /// </summary>
    /// <returns><see langword="true"/> if the specified value matches the pattern; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The time can grow with the length of the pattern times the length of the value, so limit the length of a value from
    /// an untrusted source.
    /// </remarks>
    public bool IsMatch(string value, StringComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(value);

        // Even a pattern with no literals must reject an unknown comparison.
        _ = StringComparer.FromComparison(comparison);

        // Every token but `*` matches exactly one character, so the `*`s split the pattern into segments that each
        // match a fixed number of characters. The first segment must match at the start of the value and the last
        // at the end. Each segment between them can match at its first position after the segment before it: a
        // later position only leaves less of the value for the segments after it. So no `*` needs to be revisited.
        var pattern = _pattern ?? string.Empty;
        var patternIndex = 0;
        var valueIndex = 0;

        while (patternIndex < pattern.Length && pattern[patternIndex] != '*')
        {
            if (!TryMatchToken(ref patternIndex, ref valueIndex, pattern, value, comparison))
            {
                return false;
            }
        }

        if (patternIndex == pattern.Length)
        {
            return valueIndex == value.Length;
        }

        while (true)
        {
            var segmentStart = patternIndex + 1;
            patternIndex = ReadSegment(pattern, segmentStart, out var segmentLength);

            if (patternIndex == pattern.Length)
            {
                var tailStart = value.Length - segmentLength;
                return tailStart >= valueIndex
                    && MatchesAt(pattern, segmentStart, patternIndex, value, tailStart, comparison);
            }

            if (segmentLength > 0)
            {
                var index = IndexOfSegment(pattern, segmentStart, patternIndex, segmentLength, value, valueIndex, comparison);

                if (index < 0)
                {
                    return false;
                }

                valueIndex = index + segmentLength;
            }
        }
    }

    // Returns the index of the next `*` from start, or the pattern's length, and the number of characters that the
    // tokens before it match.
    private static int ReadSegment(string pattern, int start, out int length)
    {
        length = 0;
        var index = start;

        while (index < pattern.Length && pattern[index] != '*')
        {
            index = SkipToken(pattern, index);
            length++;
        }

        return index;
    }

    // Returns the index after the token, other than `*`, that starts at index.
    private static int SkipToken(string pattern, int index)
    {
        return pattern[index] switch
        {
            '\\' => index + 2,

            // IsValid has checked that the set is closed.
            '[' => pattern.IndexOf(']', index + 1, StringComparison.Ordinal) + 1,
            _ => index + 1,
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool MatchesAt(
        string pattern,
        int patternIndex,
        int patternEnd,
        string value,
        int valueIndex,
        StringComparison comparison)
    {
        while (patternIndex < patternEnd)
        {
            if (!TryMatchToken(ref patternIndex, ref valueIndex, pattern, value, comparison))
            {
                return false;
            }
        }

        return true;
    }

    // Returns the first index from start at which the segment matches, or -1.
    private static int IndexOfSegment(
        string pattern,
        int segmentStart,
        int segmentEnd,
        int segmentLength,
        string value,
        int start,
        StringComparison comparison)
    {
        var last = value.Length - segmentLength;
        var candidate = start;

        // A short segment often matches immediately, before a search could pay for itself.
        if (comparison == StringComparison.OrdinalIgnoreCase && segmentLength == 1 && start <= last
            && MatchesAt(pattern, segmentStart, segmentEnd, value, start, comparison))
        {
            return start;
        }

        if (comparison == StringComparison.Ordinal
            || (comparison == StringComparison.OrdinalIgnoreCase && last - start + 1 >= MinPositionsForIgnoreCaseSearch))
        {
            // Jump between occurrences of the segment's longest run of literal characters.
            var (runStart, runLength, runOffset) = FindLongestLiteralRun(pattern, segmentStart, segmentEnd);
            var run = pattern.AsSpan(runStart, runLength);

            // A search that ignores case folds a surrogate pair, but a pattern matches one character at a time. No
            // character outside ASCII equals one in ASCII when an ordinal comparison ignores case.
            if (runLength > 0 && (comparison == StringComparison.Ordinal || Ascii.IsValid(run)))
            {
                while (candidate <= last)
                {
                    var remaining = value.AsSpan(candidate + runOffset, last - candidate + runLength);
                    var found = comparison == StringComparison.Ordinal
                        ? remaining.IndexOf(run)
                        : remaining.IndexOf(run, StringComparison.OrdinalIgnoreCase);

                    if (found < 0)
                    {
                        return -1;
                    }

                    candidate += found;

                    // A segment of literals alone matches wherever its run does.
                    if (runLength == segmentLength
                        || MatchesAt(pattern, segmentStart, segmentEnd, value, candidate, comparison))
                    {
                        return candidate;
                    }

                    candidate++;

                    // A literal that keeps matching without the rest of the segment saves no comparisons.
                    if (comparison == StringComparison.OrdinalIgnoreCase && found == 0 && candidate - start > 1)
                    {
                        break;
                    }
                }
            }
        }

        for (; candidate <= last; candidate++)
        {
            if (MatchesAt(pattern, segmentStart, segmentEnd, value, candidate, comparison))
            {
                return candidate;
            }
        }

        return -1;
    }

    // Finds the longest run of characters in the segment that match only themselves, with its offset in the
    // characters that the segment matches.
    private static (int Start, int Length, int Offset) FindLongestLiteralRun(string pattern, int segmentStart, int segmentEnd)
    {
        (int Start, int Length, int Offset) longest = default;
        var runStart = segmentStart;
        var runOffset = 0;
        var offset = 0;
        var index = segmentStart;

        while (true)
        {
            if (index < segmentEnd && pattern[index] is not ('\\' or '[' or '?'))
            {
                index++;
                offset++;
                continue;
            }

            if (index - runStart > longest.Length)
            {
                longest = (runStart, index - runStart, runOffset);
            }

            if (index == segmentEnd)
            {
                return longest;
            }

            index = SkipToken(pattern, index);
            offset++;
            runStart = index;
            runOffset = offset;
        }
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
                patternChar = patternToMatch[++patternIndex];
                break;

            default:
                break;
        }

        if (!CharEquals(patternChar, value[valueIndex], comparison))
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

        // IsValid has checked that the set is closed and is not empty, and that its ranges are in order.
        var openContentIndex = patternIndex + 1;
        var closeOffset = patternToMatch.AsSpan(openContentIndex).IndexOf(']');
        var set = patternToMatch.AsSpan(openContentIndex, closeOffset);
        var negated = set[0] == '^';
        var body = negated ? set[1..] : set;

        var v = value[valueIndex];
        var inSet = false;
        var idx = 0;

        while (!inSet && idx < body.Length)
        {
            if (idx + 2 < body.Length && body[idx] != '-' && body[idx + 1] == '-')
            {
                inSet = IsCharInRange(v, body[idx], body[idx + 2], comparison);
                idx += 3;
            }
            else
            {
                inSet = CharEquals(body[idx], v, comparison);
                idx++;
            }
        }

        if (inSet == negated)
        {
            return false;
        }

        patternIndex = openContentIndex + closeOffset + 1;
        valueIndex++;
        return true;
    }

    private static bool CharEquals(char patternChar, char valueChar, StringComparison comparison)
    {
        return patternChar == valueChar
            || (comparison != StringComparison.Ordinal
                && System.MemoryExtensions.Equals([patternChar], [valueChar], comparison));
    }

    private static bool IsCharInRange(char value, char rangeStart, char rangeEnd, StringComparison comparison)
    {
        if (value >= rangeStart && value <= rangeEnd)
        {
            return true;
        }

        // A range is ASCII, so its only case variants are too. Invariant lower case would add the Kelvin sign to [a-z].
        if (!char.IsAsciiLetter(value)
            || comparison is not (StringComparison.OrdinalIgnoreCase
                or StringComparison.InvariantCultureIgnoreCase
                or StringComparison.CurrentCultureIgnoreCase))
        {
            return false;
        }

        var otherCase = (char)(value ^ 0x20);
        return otherCase >= rangeStart && otherCase <= rangeEnd;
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
