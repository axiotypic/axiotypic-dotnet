// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Values.Runtime.InteropServices;

namespace Axiotypic.Values;

// Span helpers for validating and trimming values. A check is true for an empty span, as Enumerable.All is.
internal static class SpanExtensions
{
    private static readonly SearchValues<byte> s_letterBytes =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"u8);

    private static readonly SearchValues<char> s_letterChars =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    private static readonly SearchValues<byte> s_letterAndDigitBytes =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"u8);

    private static readonly SearchValues<char> s_letterAndDigitChars =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789");

    public static ReadOnlySpan<byte> AsBytes(this ReadOnlySpan<AsciiChar> span)
    {
        return ValuesMarshal.AsBytes(span);
    }

    public static bool ContainsOnlyAsciiLetters(this ReadOnlySpan<AsciiChar> value)
    {
        return value.AsBytes().ContainsOnlyAsciiLetters();
    }

    public static bool ContainsOnlyAsciiLetters(this ReadOnlySpan<byte> value)
    {
        return !value.ContainsAnyExcept(s_letterBytes);
    }

    public static bool ContainsOnlyAsciiLetters(this ReadOnlySpan<char> value)
    {
        return !value.ContainsAnyExcept(s_letterChars);
    }

    public static bool ContainsOnlyAsciiLettersOrDigits(this ReadOnlySpan<AsciiChar> value)
    {
        return value.AsBytes().ContainsOnlyAsciiLettersOrDigits();
    }

    public static bool ContainsOnlyAsciiLettersOrDigits(this ReadOnlySpan<byte> value)
    {
        return !value.ContainsAnyExcept(s_letterAndDigitBytes);
    }

    public static bool ContainsOnlyAsciiLettersOrDigits(this ReadOnlySpan<char> value)
    {
        return !value.ContainsAnyExcept(s_letterAndDigitChars);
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
