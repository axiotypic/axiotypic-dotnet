// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

// The rules for names are in "Variable names" in the documentation of IBM SPSS Statistics:
// https://www.ibm.com/docs/en/SSLVMB_25.0.0/statistics_mainhelp_ddita/spss/base/dataedit_variable_names.html
internal sealed class SavNames
{
    private const int MaxBytes = 64;
    private const int MaxShort = 8;

    private static readonly HashSet<string> s_reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "ALL", "AND", "BY", "EQ", "GE", "GT", "LE", "LT", "NE", "NOT", "OR", "TO", "WITH",
    };

    private readonly HashSet<string> _used = new(StringComparer.Ordinal);
    private int _next;

    // Null if SPSS allows the name.
    internal static string? Problem(string name)
    {
        // Half of a surrogate pair gives the replacement character here, which is not a letter.
        var first = name.EnumerateRunes().First();
        return first.Value != '@' && !Rune.IsLetter(first) ? "does not start with a letter"
            : name.EnumerateRunes().Any(rune => !IsAllowed(rune)) ? "has a character other than a letter, a digit or one of . _ @ # $"
            : s_reserved.Contains(name) ? "is a keyword of SPSS"
            : SavWriter.Utf8.GetByteCount(name) > MaxBytes ? $"has more than {MaxBytes} bytes"
            : null;
    }

    // Each variable also has a name for old programs, with up to 8 capital letters, digits and signs. A name that fits
    // stays the same. The others are cut, or numbered if that is not enough.
    internal static string[] Shorten(IReadOnlyList<string> names, out SavNames others)
    {
        others = new();
        string?[] result = new string?[names.Count];
        foreach (bool mayCut in new[] { false, true })
        {
            for (int i = 0; i < result.Length; i++)
            {
                if (result[i] is null && Ascii.IsValid(names[i]) && (mayCut || names[i].Length <= MaxShort))
                {
                    string name = names[i][..Math.Min(names[i].Length, MaxShort)].ToUpperInvariant();
                    result[i] = others._used.Add(name) ? name : null;
                }
            }
        }

        for (int i = 0; i < result.Length; i++)
        {
            result[i] ??= others.Next();
        }

        return result!;
    }

    // A name that no variable has, for the further parts of a long text.
    internal string Next()
    {
        string name;
        do
        {
            name = string.Create(CultureInfo.InvariantCulture, $"V{++_next}");
        }
        while (!_used.Add(name));
        return name;
    }

    // Some scripts write a vowel as a mark on the letter before it.
    private static bool IsAllowed(Rune rune) => rune.Value is '.' or '_' or '@' or '#' or '$' || Rune.IsLetterOrDigit(rune)
        || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
}
