// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Runtime.InteropServices;

namespace Axiotypic.Values;

// Span helpers for validating and trimming values. All are true for an empty span, as Enumerable.All is.
internal static class SpanExtensions
{
    private static readonly SearchValues<byte> s_asciiLetters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"u8);

    private static readonly SearchValues<byte> s_asciiLettersAndDigits =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"u8);

    public static ReadOnlySpan<byte> AsBytes(this ReadOnlySpan<AsciiChar> span)
    {
        return ValuesMarshal.AsBytes(span);
    }

    public static bool All<T>(this ReadOnlySpan<T> values, Func<T, bool> predicate)
    {
        foreach (var value in values)
        {
            if (!predicate(value))
            {
                return false;
            }
        }

        return true;
    }

    public static bool ContainsOnlyAsciiLetters(this ReadOnlySpan<AsciiChar> value)
    {
        return !ValuesMarshal.AsBytes(value).ContainsAnyExcept(s_asciiLetters);
    }

    public static bool ContainsOnlyAsciiLettersOrDigits(this ReadOnlySpan<AsciiChar> value)
    {
        return !ValuesMarshal.AsBytes(value).ContainsAnyExcept(s_asciiLettersAndDigits);
    }

    // Trims at most one `value` from each end, so "//a//" keeps one '/' at each end.
    public static ReadOnlySpan<char> TrimOnce(this ReadOnlySpan<char> span, char value)
    {
        if (!span.IsEmpty && span[0] == value)
        {
            span = span[1..];
        }

        if (!span.IsEmpty && span[^1] == value)
        {
            span = span[..^1];
        }

        return span;
    }
}
