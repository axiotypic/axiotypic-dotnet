// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>Text as a terminal shows it: without control characters, and with a width in columns.</summary>
internal static class DisplayText
{
    /// <summary>
    /// The characters that take two columns: those that Unicode 18.0 lists as wide or full-width in
    /// https://www.unicode.org/Public/18.0.0/ucd/EastAsianWidth.txt, with neighboring ranges joined.
    /// </summary>
    private static readonly (int First, int Last)[] s_wide =
    [
        (0x1100, 0x115F), (0x231A, 0x231B), (0x2329, 0x232A), (0x23E9, 0x23EC), (0x23F0, 0x23F0), (0x23F3, 0x23F3),
        (0x25FD, 0x25FE), (0x2614, 0x2615), (0x2630, 0x2637), (0x2648, 0x2653), (0x267F, 0x267F), (0x268A, 0x268F),
        (0x2693, 0x2693), (0x26A1, 0x26A1), (0x26AA, 0x26AB), (0x26BD, 0x26BE), (0x26C4, 0x26C5), (0x26CE, 0x26CE),
        (0x26D4, 0x26D4), (0x26EA, 0x26EA), (0x26F2, 0x26F3), (0x26F5, 0x26F5), (0x26FA, 0x26FA), (0x26FD, 0x26FD),
        (0x2705, 0x2705), (0x270A, 0x270B), (0x2728, 0x2728), (0x274C, 0x274C), (0x274E, 0x274E), (0x2753, 0x2755),
        (0x2757, 0x2757), (0x2795, 0x2797), (0x27B0, 0x27B0), (0x27BF, 0x27BF), (0x2B1B, 0x2B1C), (0x2B50, 0x2B50),
        (0x2B55, 0x2B55), (0x2E80, 0x2E99), (0x2E9B, 0x2EF3), (0x2F00, 0x2FD5), (0x2FF0, 0x303E), (0x3041, 0x3096),
        (0x3099, 0x30FF), (0x3105, 0x312F), (0x3131, 0x318E), (0x3190, 0x31E5), (0x31EF, 0x321E), (0x3220, 0x3247),
        (0x3250, 0xA48C), (0xA490, 0xA4C6), (0xA960, 0xA97C), (0xAC00, 0xD7A3), (0xF900, 0xFAFF), (0xFE10, 0xFE19),
        (0xFE30, 0xFE52), (0xFE54, 0xFE66), (0xFE68, 0xFE6B), (0xFF01, 0xFF60), (0xFFE0, 0xFFE6), (0x16FE0, 0x16FE4),
        (0x16FF0, 0x16FF6), (0x17000, 0x18CDA), (0x18CFF, 0x18D20), (0x18D80, 0x18DF2), (0x18E00, 0x19191),
        (0x191A0, 0x191D2), (0x1AFF0, 0x1AFF3), (0x1AFF5, 0x1AFFB), (0x1AFFD, 0x1AFFE), (0x1B000, 0x1B128),
        (0x1B132, 0x1B132), (0x1B150, 0x1B152), (0x1B155, 0x1B155), (0x1B164, 0x1B168), (0x1B170, 0x1B2FB),
        (0x1D300, 0x1D356), (0x1D360, 0x1D376), (0x1F004, 0x1F004), (0x1F0CF, 0x1F0CF), (0x1F18E, 0x1F18E),
        (0x1F191, 0x1F19A), (0x1F1AE, 0x1F1AE), (0x1F200, 0x1F202), (0x1F210, 0x1F23B), (0x1F240, 0x1F248),
        (0x1F250, 0x1F251), (0x1F260, 0x1F265), (0x1F300, 0x1F320), (0x1F32D, 0x1F335), (0x1F337, 0x1F37C),
        (0x1F37E, 0x1F393), (0x1F3A0, 0x1F3CA), (0x1F3CF, 0x1F3D3), (0x1F3E0, 0x1F3F0), (0x1F3F4, 0x1F3F4),
        (0x1F3F8, 0x1F43E), (0x1F440, 0x1F440), (0x1F442, 0x1F4FC), (0x1F4FF, 0x1F53D), (0x1F54B, 0x1F54E),
        (0x1F550, 0x1F567), (0x1F57A, 0x1F57A), (0x1F595, 0x1F596), (0x1F5A4, 0x1F5A4), (0x1F5FB, 0x1F64F),
        (0x1F680, 0x1F6C5), (0x1F6CC, 0x1F6CC), (0x1F6D0, 0x1F6D2), (0x1F6D5, 0x1F6D9), (0x1F6DC, 0x1F6DF),
        (0x1F6EB, 0x1F6EC), (0x1F6F4, 0x1F6FC), (0x1F7DA, 0x1F7DA), (0x1F7E0, 0x1F7EB), (0x1F7F0, 0x1F7F0),
        (0x1F90C, 0x1F93A), (0x1F93C, 0x1F945), (0x1F947, 0x1F9FF), (0x1FA70, 0x1FA7C), (0x1FA80, 0x1FAC6),
        (0x1FAC8, 0x1FAC8), (0x1FACC, 0x1FADD), (0x1FADF, 0x1FAEB), (0x1FAEF, 0x1FAFA), (0x20000, 0x2FFFD),
        (0x30000, 0x3FFFD),
    ];

    /// <summary>
    /// A message as an output with this encoding shows it. Its line breaks and tabs stay, because a message can have several
    /// lines.
    /// </summary>
    public static string Message(Encoding encoding, string message) => Message(encoding, message, null);

    public static string Message(Encoding encoding, string message, Encoding? terminal) => In(encoding, Escape(message, keepsLines: true), terminal);

    /// <summary>
    /// The marks that .NET puts in numbers and dates in some cultures, such as before the minus sign in Hebrew. They keep a sign
    /// on its side of the number. They do not reverse text, as the characters from U+202A to U+202E can.
    /// </summary>
    public static SearchValues<char> DirectionMarks { get; } = SearchValues.Create("\u061C\u200E\u200F");

    /// <summary>
    /// A piece of text as an output with this encoding shows it. A direction mark of a number or a date stays, or is left out if
    /// the encoding lacks it.
    /// </summary>
    public static string Of(TextRun run, Encoding encoding) => Of(run, encoding, null);

    public static string Of(TextRun run, Encoding encoding, Encoding? terminal) =>
        Join(run, text => In(encoding, Escape(text), terminal), mark => Keeps(encoding, mark) && (terminal is null || Keeps(terminal, mark)));

    private static bool Keeps(Encoding encoding, string mark) => HasEveryCharacter(encoding) || Written(encoding, mark) == mark;

    /// <summary>The same for an output that can write every character, whatever its encoding is.</summary>
    public static string Of(TextRun run) => Join(run, Escape, _ => true);

    private static string Join(TextRun run, Func<string, string> show, Func<string, bool> keeps)
    {
        if (run.Marks.IsEmpty)
        {
            return show(run.Text);
        }

        var shown = new StringBuilder(run.Text.Length);
        var start = 0;
        foreach (var index in run.Marks)
        {
            var mark = run.Text[index].ToString();
            _ = shown.Append(show(run.Text[start..index])).Append(keeps(mark) ? mark : "");
            start = index + 1;
        }

        return shown.Append(show(run.Text[start..])).ToString();
    }

    /// <summary>Replaces each character that could act on a terminal with an escape that shows it.</summary>
    public static string Escape(string text) => Escape(text, keepsLines: false);

    /// <summary>The same, but line breaks and tabs can stay. A carriage return on its own is not a line break.</summary>
    private static string Escape(string text, bool keepsLines)
    {
        StringBuilder? escaped = null;
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsSurrogate(character))
            {
                if (char.IsSurrogatePair(text, index))
                {
                    index++;
                    continue;
                }
            }
            else if (!IsActive(character))
            {
                continue;
            }

            escaped ??= new StringBuilder(text.Length);
            _ = escaped.Append(text, start, index - start);
            _ = character switch
            {
                '\n' or '\t' when keepsLines => escaped.Append(character),
                '\r' when keepsLines && index + 1 < text.Length && text[index + 1] is '\n' => escaped.Append(character),
                '\n' => escaped.Append("\\n"),
                '\r' => escaped.Append("\\r"),
                '\t' => escaped.Append("\\t"),
                // A strict Unicode writer would reject a lone surrogate, even in an error message.
                _ when char.IsSurrogate(character) => escaped.Append('\uFFFD'),
                _ => escaped.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}"),
            };
            start = index + 1;
        }

        return escaped?.Append(text, start, text.Length - start).ToString() ?? text;
    }

    /// <summary>
    /// A writer in memory can stand in for a terminal with another encoding. Account for both before measuring the text.
    /// </summary>
    public static string In(Encoding encoding, string text, Encoding? terminal) =>
        In(encoding, terminal is null || ReferenceEquals(encoding, terminal) ? text : In(terminal, text));

    /// <summary>
    /// Text as an output with this encoding shows it. An encoding that is not Unicode writes <c>?</c>, or a character that
    /// looks alike, for one that it lacks. The code pages of a Windows console also write some characters as control
    /// characters. In 437 an arrow to the left is the escape character. Those are shown as escapes, and so is a character that
    /// a strict encoding refuses.
    /// </summary>
    public static string In(Encoding encoding, string text)
    {
        if (HasEveryCharacter(encoding) || Ascii.IsValid(text))
        {
            return text;
        }

        var shown = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.IsAscii)
            {
                _ = shown.Append((char)rune.Value);
                continue;
            }

            var character = rune.ToString();
            if (Written(encoding, character) is { } written && !written.Any(IsActive))
            {
                _ = shown.Append(written);
            }
            else
            {
                foreach (var unit in character)
                {
                    _ = shown.Append(CultureInfo.InvariantCulture, $"\\u{(int)unit:X4}");
                }
            }
        }

        return shown.ToString();
    }

    /// <summary>What an encoding makes of a character, or <see langword="null"/> if it refuses it.</summary>
    private static string? Written(Encoding encoding, string character)
    {
        try
        {
            return encoding.GetString(encoding.GetBytes(character));
        }
        catch (EncoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>Whether an encoding is a form of Unicode. UTF-16 is that of a writer in memory.</summary>
    public static bool HasEveryCharacter(Encoding encoding) => encoding.CodePage is 65001 or 1200 or 1201 or 12000 or 12001;

    /// <summary>How many columns the text takes.</summary>
    public static int Width(string text)
    {
        if (Ascii.IsValid(text))
        {
            return text.Length;
        }

        var width = 0;
        for (var rest = text.AsSpan(); rest.Length > 0;)
        {
            var element = rest[..StringInfo.GetNextTextElementLength(rest)];
            width += ElementWidth(element);
            rest = rest[element.Length..];
        }

        return width;
    }

    /// <summary>
    /// How many columns the longest part takes that a line break cannot divide. A line can break at a space, and also beside a
    /// character that takes two columns, because Chinese and Japanese have no spaces.
    /// </summary>
    public static int LongestWord(string text)
    {
        var (longest, word) = (0, 0);
        for (var rest = text.AsSpan(); rest.Length > 0;)
        {
            var element = rest[..StringInfo.GetNextTextElementLength(rest)];
            var width = ElementWidth(element);
            word = element is " " ? 0 : width > 1 ? width : word + width;
            longest = Math.Max(longest, word);
            word = width > 1 ? 0 : word;
            rest = rest[element.Length..];
        }

        return longest;
    }

    /// <summary>
    /// Divides text into lines that are no wider than a limit. A new line stands for a space where there is one, and otherwise
    /// comes between two characters.
    /// </summary>
    public static IReadOnlyList<string> Wrap(string text, int width) => [.. WrapRanges(text, width).Select(line => text[line])];

    /// <summary>Where the lines from <see cref="Wrap"/> are in the text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="width">The limit.</param>
    /// <param name="keepsSpaces">Whether a line breaks only where it is full, so that no space is lost.</param>
    public static IReadOnlyList<Range> WrapRanges(string text, int width, bool keepsSpaces = false)
    {
        // Check the whole value once. Scanning the remainder for each line would make long values expensive.
        var isAscii = Ascii.IsValid(text);
        if (isAscii && text.Length <= width)
        {
            return [Range.All];
        }

        var lines = new List<Range>();
        var start = 0;
        for (int fit; (fit = LengthWithin(text.AsSpan(start), width, isAscii, out var space)) < text.Length - start;)
        {
            var isAtSpace = space > 0 && !keepsSpaces;
            var end = start + (isAtSpace ? space : fit);
            lines.Add(start..end);
            start = isAtSpace ? end + 1 : end;
        }

        if (start < text.Length || lines.Count is 0)
        {
            lines.Add(start..text.Length);
        }

        return lines;
    }

    /// <summary>How much text fits, and the last space a line break can replace, including one just beyond the limit.</summary>
    private static int LengthWithin(ReadOnlySpan<char> text, int width, bool isAscii, out int space)
    {
        if (isAscii)
        {
            // Every character of escaped ASCII text takes one cell, and every space stands alone.
            var fit = Math.Min(text.Length, Math.Max(1, width));
            space = fit < text.Length ? text[..(fit + 1)].LastIndexOf(' ') : -1;
            return fit;
        }

        var length = 0;
        space = -1;
        for (var used = 0; length < text.Length;)
        {
            var element = text.Slice(length, StringInfo.GetNextTextElementLength(text[length..]));
            // A space with a combining mark must stay with the mark.
            if (element is " ")
            {
                space = length;
            }

            used += ElementWidth(element);
            if (used > width && length > 0)
            {
                break;
            }

            length += element.Length;
        }

        return length;
    }

    /// <summary>
    /// Whether a character is a control character, starts a new line, or turns the direction of the text around it. The last
    /// kind can show the text in another order than it has.
    /// </summary>
    private static bool IsActive(char character) =>
        char.IsControl(character) || character is '\u2028' or '\u2029'
            or '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    /// <summary>The width of what a reader sees as one character. It can be several, such as a letter and its accent.</summary>
    private static int ElementWidth(ReadOnlySpan<char> element)
    {
        var (width, flags) = (0, 0);
        foreach (var rune in element.EnumerateRunes())
        {
            // Two regional indicators are one flag. U+FE0F asks for the picture of the character before it.
            flags += rune.Value is >= 0x1F1E6 and <= 0x1F1FF ? 1 : 0;
            width = Math.Max(width, flags is 2 || rune.Value is 0xFE0F ? 2 : RuneWidth(rune));
        }

        return width;
    }

    private static int RuneWidth(Rune rune) =>
        // Unicode has the soft hyphen (U+00AD) as a format character, but terminals show it.
        rune.IsAscii || rune.Value is 0xAD ? 1
        : Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format ? 0
        : IsWide(rune.Value) ? 2 : 1;

    private static bool IsWide(int value)
    {
        var (low, high) = (0, s_wide.Length - 1);
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (value > s_wide[middle].Last)
            {
                low = middle + 1;
            }
            else if (value < s_wide[middle].First)
            {
                high = middle - 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }
}
