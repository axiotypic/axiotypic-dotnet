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

    // A comma after hours and minutes can introduce a date, as in "12:34,2024-05-17".
    // A fraction follows a full time, which can have whitespace around either colon.
    private static bool FollowsSeconds(ReadOnlySpan<char> prefix)
    {
        if (prefix.IsEmpty || prefix[^1] is not ('.' or ','))
        {
            return false;
        }

        var time = prefix[..^1];
        for (var i = 0; i < 2; i++)
        {
            var start = time.LastIndexOfAnyExceptInRange('0', '9') + 1;
            if (start == time.Length)
            {
                return false;
            }

            var before = time[..start].TrimEnd();
            if (!before.EndsWith(':'))
            {
                return false;
            }

            time = before[..^1].TrimEnd();
        }

        return !time.IsEmpty && char.IsAsciiDigit(time[^1]);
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
            if (TryParseInvariant(text, out var moved) && moved == firstOfMonth.AddDays(7))
            {
                return true;
            }

            text[i] = '1';
        }

        return false;
    }

    public static bool TryParseInvariant(ReadOnlySpan<char> s, out DateOnly date)
    {
        if (!DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time))
        {
            date = default;
            return false;
        }

        date = DateOnly.FromDateTime(time.DateTime);
        if (time.TimeOfDay == TimeSpan.Zero && date != DateOnly.MinValue && IsEndOfDay(s))
        {
            date = date.AddDays(-1);
        }

        return true;
    }

    // The framework rolls 24:00 into the next day. Rounding seconds to seven fractional digits
    // can also turn the end of the day into midnight.
    private static bool IsEndOfDay(ReadOnlySpan<char> s)
    {
        var colon = s.IndexOf(':');
        if (colon < 0)
        {
            return false;
        }

        var prefix = s[..colon].TrimEnd();
        if (prefix.EndsWith("24", StringComparison.Ordinal) && (prefix.Length == 2 || !char.IsAsciiDigit(prefix[^3])))
        {
            return true;
        }

        var fraction = s.IndexOf("9999999", StringComparison.Ordinal);
        return fraction > 0 && FollowsSeconds(s[..fraction]);
    }
}
