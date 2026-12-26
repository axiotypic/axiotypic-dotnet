// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Runtime.Helpers;

namespace Axiotypic.Values;

// The framework's date parsers supply parts that the text leaves out: the current year, or the first day of the month.
internal static class DateText
{
    public static bool ContainsYear(ReadOnlySpan<char> s, int year)
    {
        Span<char> digits = stackalloc char[5]; // The Buddhist calendar passes 9999 within the range of DateOnly.
        _ = year.TryFormat(digits, out var written, "0000", CultureInfo.InvariantCulture);
        var i = 0;
        while (i < s.Length)
        {
            if (!char.IsAsciiDigit(s[i]))
            {
                i++;
                continue;
            }

            var start = i++;
            while (i < s.Length && char.IsAsciiDigit(s[i]))
            {
                i++;
            }

            if (s[start..i].SequenceEqual(digits[..written]) && !FollowsSeconds(s[..start]))
            {
                return true;
            }
        }

        return false;
    }

    // In "05/17/24 12:34:56.2024" the four digits belong to the time, not the date.
    private static bool FollowsSeconds(ReadOnlySpan<char> prefix)
    {
        if (prefix.IsEmpty || prefix[^1] is not ('.' or ','))
        {
            return false;
        }

        var separator = prefix[..^1].LastIndexOfAnyExceptInRange('0', '9');
        return separator >= 0 && prefix[separator] == ':';
    }

    // The day is in the text if changing a number that ends in 1 to end in 8 moves the date by one week. A whole week
    // keeps the name of the day right.
    public static bool ContainsFirstDay(ReadOnlySpan<char> s, DateOnly firstOfMonth)
    {
        s = s.Trim();
        Span<char> text = MemoryThresholds.CanStackalloc<char>(s.Length) ? stackalloc char[s.Length] : new char[s.Length];
        s.CopyTo(text);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '1' || (i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])))
            {
                continue;
            }

            text[i] = '8';
            if (TryParseInvariant(text, out var moved)
                && DateOnly.FromDateTime(moved.DateTime) == firstOfMonth.AddDays(7))
            {
                return true;
            }

            text[i] = '1';
        }

        return false;
    }

    public static bool TryParseInvariant(ReadOnlySpan<char> s, out DateTimeOffset result)
    {
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out result);
    }
}
