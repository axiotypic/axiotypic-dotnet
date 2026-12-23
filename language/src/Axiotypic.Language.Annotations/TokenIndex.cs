// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Language.Annotations.Serialization;

namespace Axiotypic.Language.Annotations;

// Adapted from https://github.com/ArthurDevNL/CoNLL-U/blob/main/Conllu/Conllu/TokenIdentifier.cs
// Copyright (c) 2021 Arthur. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Identifies the position of a token in a sentence. Supports single tokens, multi-word
/// token ranges (e.g. <c>1-2</c>) and empty nodes (e.g. <c>1.2</c>).
/// </summary>
[JsonConverter(typeof(JsonStringTokenIdentifierConverter))]
public readonly struct TokenIndex
    : IComparable<TokenIndex>,
      IEquatable<TokenIndex>,
      ISpanFormattable,
      ISpanParsable<TokenIndex>,
      IRepeatableHash64
{
    /// <summary>
    /// The maximum number of characters required to format a value as a string.
    /// </summary>
    public const int MaxSerializedCharLength = 21;

    private const char RangeSeparator = '-';
    private const char SpanSeparator = '.';

    /// <summary>
    /// Initializes a new <see cref="TokenIndex"/>.
    /// </summary>
    /// <param name="start">The index, starting at 1, of the token (or the start of a multi-word range). For empty
    /// nodes, the index of the word before it, or 0 at the start of the sentence.</param>
    /// <param name="end">The end of a multi-word range; equal to <paramref name="start"/> for single tokens.</param>
    /// <param name="emptyId">For empty nodes, the second number in the ID.</param>
    public TokenIndex(int start, int? end = null, int? emptyId = null)
    {
        Guard.IsGreaterThanOrEqualTo(start, emptyId is null ? 1 : 0);

        if (end is not null)
        {
            Guard.IsGreaterThanOrEqualTo(end.Value, start);
        }

        if (end is not null && emptyId is not null && end.Value != start)
        {
            ThrowHelper.ThrowArgumentException(
                nameof(end), "An index cannot have both a range and an empty-node number.");
        }

        if (emptyId is not null)
        {
            Guard.IsGreaterThan(emptyId.Value, 0);
        }

        Start = start;
        End = end ?? start;
        EmptyId = emptyId;
    }

    /// <summary>
    /// The token's index, the start of a multiword range, or the integer part of an empty-node ID.
    /// </summary>
    public int Start { get; }

    /// <summary>
    /// In the case of a multiword token (e.g. 1-2 or 3-5), End identifies
    /// the end of the range. For a single token, End is the same as Start.
    /// </summary>
    public int End { get; }

    /// <summary>
    /// In the case of an empty node ID (e.g. 1.2 or 3.5), the EmptyId is
    /// the second number in the ID.
    /// </summary>
    public int? EmptyId { get; }

    /// <summary>
    /// <see langword="true"/> if this is a multi-word token index (i.e. <see cref="End"/> is greater than <see cref="Start"/>).
    /// </summary>
    public bool IsMultiwordIndex => End > Start;

    /// <summary>
    /// <see langword="true"/> if this index identifies an empty node.
    /// </summary>
    public bool IsEmptyNode => EmptyId is not null;

    /// <summary>
    /// Compares <see cref="Start"/>, then <see cref="End"/>, then <see cref="EmptyId"/> in ascending order.
    /// An absent <see cref="EmptyId"/> compares as zero.
    /// </summary>
    public int CompareTo(TokenIndex other)
    {
        if (Start != other.Start)
        {
            return Start.CompareTo(other.Start);
        }

        if (End != other.End)
        {
            return End.CompareTo(other.End);
        }

        if (EmptyId != other.EmptyId)
        {
            return EmptyId.GetValueOrDefault().CompareTo(other.EmptyId.GetValueOrDefault());
        }

        return 0;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is TokenIndex ti && Equals(ti);
    }

    /// <inheritdoc/>
    public bool Equals(TokenIndex other)
    {
        return CompareTo(other) == 0;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Start, End, EmptyId);
    }

    /// <summary>Returns <see langword="true"/> if <paramref name="li"/> is greater than <paramref name="ri"/>.</summary>
    public static bool operator >(TokenIndex li, TokenIndex ri)
    {
        return li.CompareTo(ri) > 0;
    }

    /// <summary>Returns <see langword="true"/> if <paramref name="li"/> is less than <paramref name="ri"/>.</summary>
    public static bool operator <(TokenIndex li, TokenIndex ri)
    {
        return li.CompareTo(ri) < 0;
    }

    /// <summary>Returns <see langword="true"/> if <paramref name="li"/> is greater than or equal to <paramref name="ri"/>.</summary>
    public static bool operator >=(TokenIndex li, TokenIndex ri)
    {
        return li.CompareTo(ri) >= 0;
    }

    /// <summary>Returns <see langword="true"/> if <paramref name="li"/> is less than or equal to <paramref name="ri"/>.</summary>
    public static bool operator <=(TokenIndex li, TokenIndex ri)
    {
        return li.CompareTo(ri) <= 0;
    }

    /// <summary>Returns <see langword="true"/> if the two values are equal.</summary>
    public static bool operator ==(TokenIndex li, TokenIndex ri)
    {
        return li.CompareTo(ri) == 0;
    }

    /// <summary>Returns <see langword="true"/> if the two values are not equal.</summary>
    public static bool operator !=(TokenIndex li, TokenIndex ri)
    {
        return li.CompareTo(ri) != 0;
    }

    /// <summary>
    /// Returns whether the index is the same or in the range of the span in case of a multi word index
    /// </summary>
    public bool IsInRange(int index)
    {
        if (!IsMultiwordIndex)
        {
            return index == Start;
        }

        return index >= Start && index <= End;
    }

    /// <summary>
    /// Tries to format the value into the provided destination buffer.
    /// </summary>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten)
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
        if (Start.TryFormat(destination, out charsWritten, default, CultureInfo.InvariantCulture))
        {
            if (IsMultiwordIndex || IsEmptyNode)
            {
                if (IsMultiwordIndex)
                {
                    if (destination.Length > charsWritten)
                    {
                        destination[charsWritten++] = RangeSeparator;

                        if (End.TryFormat(destination[charsWritten..],
                            out var cwSpanId, default, CultureInfo.InvariantCulture))
                        {
                            charsWritten += cwSpanId;
                            return true;
                        }

                        charsWritten = 0;
                        return false;
                    }
                }
                else if (IsEmptyNode)
                {
                    if (destination.Length > charsWritten)
                    {
                        destination[charsWritten++] = SpanSeparator;

                        if (EmptyId!.Value.TryFormat(destination[charsWritten..],
                            out var cwSubId, default, CultureInfo.InvariantCulture))
                        {
                            charsWritten += cwSubId;
                            return true;
                        }

                        charsWritten = 0;
                        return false;
                    }
                }
            }
            else
            {
                return true;
            }
        }

        charsWritten = 0;
        return false;
    }

    internal int GetCharCount()
    {
        var count = ConlluText.GetCharCount(Start);

        if (IsMultiwordIndex)
        {
            count += 1 + ConlluText.GetCharCount(End);
        }
        else if (IsEmptyNode)
        {
            count += 1 + ConlluText.GetCharCount(EmptyId!.Value);
        }

        return count;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(default, default);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        Span<char> buffer = stackalloc char[MaxSerializedCharLength];

        if (TryFormat(buffer, out var charsWritten, default, default))
        {
            return buffer[..charsWritten].ToString();
        }

        return ThrowHelper.ThrowFormatException<string>(
            "Could not format token identifier to string.");
    }

    /// <summary>
    /// Parses a <see cref="TokenIndex"/> from the specified character span.
    /// </summary>
    public static TokenIndex Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, default);
    }

    /// <inheritdoc/>
    public static TokenIndex Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<TokenIndex>(
            $"Cannot parse '{s}' as {nameof(TokenIndex)}.");
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out TokenIndex result)
    {
        if (s.Contains(SpanSeparator))
        {
            Span<Range> ranges = stackalloc Range[3];

            var r = s.Split(ranges, SpanSeparator);

            if (r != 2)
            {
                goto Fail;
            }

            if (TryParseNumber(s[ranges[0]], out var id)
                && TryParseNumber(s[ranges[1]], out var emptyId)
                && emptyId >= 1)
            {
                result = new(id, emptyId: emptyId);
                return true;
            }
        }
        else if (s.Contains(RangeSeparator))
        {
            Span<Range> ranges = stackalloc Range[3];

            var r = s.Split(ranges, RangeSeparator);

            if (r != 2)
            {
                goto Fail;
            }

            if (TryParseNumber(s[ranges[0]], out var id)
                && TryParseNumber(s[ranges[1]], out var spanId)
                && id >= 1
                && spanId >= id)
            {
                result = new(id, end: spanId);
                return true;
            }
        }
        else
        {
            if (TryParseNumber(s, out var id) && id >= 1)
            {
                result = new(id);
                return true;
            }
        }

    Fail:
        result = default;
        return false;
    }

    /// <summary>
    /// Parses a CoNLL-U number, which has digits only: no sign, no spaces and no null characters, which
    /// <see cref="int"/> allows at the end.
    /// </summary>
    internal static bool TryParseNumber(ReadOnlySpan<char> s, out int result)
    {
        result = 0;
        return !s.EndsWith('\0')
            && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out result);
    }

    /// <summary>
    /// Parses a <see cref="TokenIndex"/> from the specified string.
    /// </summary>
    public static TokenIndex Parse(string s)
    {
        return Parse(s, default);
    }

    /// <summary>
    /// Parses a <see cref="TokenIndex"/> from the specified string using the invariant culture.
    /// </summary>
    public static TokenIndex ParseInvariant(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static TokenIndex Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);

        if (TryParse(s.AsSpan(), provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<TokenIndex>(
            $"Cannot parse '{s}' as {nameof(TokenIndex)}.");
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        out TokenIndex result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Creates a <see cref="TokenIndex"/> for a single token at the specified position.
    /// </summary>
    public static TokenIndex FromInt32(int index)
    {
        return new(index);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var h0 = RepeatableHash64Provider.Default.GetRepeatableHashCode(Start);
        var h1 = RepeatableHash64Provider.Default.GetRepeatableHashCode(End);
        var h2 = RepeatableHash64Provider.Default.GetRepeatableHashCode(EmptyId ?? -1);
        return RepeatableHash64Provider.Default.CombineHashCodes(h0, h1, h2);
    }

    /// <summary>
    /// Explicitly converts an <see cref="int"/> to a <see cref="TokenIndex"/>.
    /// </summary>
    public static explicit operator TokenIndex(int index)
    {
        return FromInt32(index);
    }
}
