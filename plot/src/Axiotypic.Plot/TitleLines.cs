// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>A title on one line, or broken at spaces into the fewest lines that fit.</summary>
/// <param name="Lines">The lines from first to last. A blank title has none, and one that does not fit has one.</param>
/// <param name="Need">The room that the title needs, on as many lines as <paramref name="Tried"/> says.</param>
/// <param name="Tried">The number of lines that need this room.</param>
/// <param name="Fits">Whether each line fits.</param>
internal sealed record TitleLines(ImmutableArray<string> Lines, double Need, int Tried, bool Fits)
{
    private const int MaxLines = 3;

    /// <summary>Returns the height of the lines, without a gap after them.</summary>
    public double Height(double lineHeight) => Lines.Length * lineHeight;

    /// <summary>Breaks a title only if it is longer than the room for a line.</summary>
    /// <remarks>
    /// The breaks for a number of lines make the longest line as short as possible, whatever the room is. More room can therefore
    /// never need more lines.
    /// </remarks>
    public static TitleLines Break(string? title, double room, TextMeasurer text)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return new([], 0, 0, true);
        }

        // Written so that NaN, which huge text can give, does not fit.
        var length = text.Measure(title);
        var whole = new TitleLines([title], length, 1, length <= room);

        // A break saves only the spaces around it. Do not measure the parts of a title that is far too long,
        // because the cost of that grows faster than the title.
        if (whole.Fits || !(length <= 2 * MaxLines * room))
        {
            return whole;
        }

        var words = FindWords(title);
        var tried = whole;

        // One line can fit without the spaces around the title.
        for (var count = 1; count <= Math.Min(MaxLines, words.Length); count++)
        {
            var (lines, longest) = Split(words, count);
            tried = new(lines, longest, count, longest <= room);
            if (tried.Fits)
            {
                return tried;
            }
        }

        // One line keeps a title that fails from causing other faults.
        return tried with { Lines = whole.Lines };

        (ImmutableArray<string> Lines, double Longest) Split(ReadOnlySpan<Range> part, int count)
        {
            if (count == 1)
            {
                var line = title[part[0].Start..part[^1].End];
                return ([line], text.Measure(line));
            }

            // More words make the first line longer and the rest shorter. Find where the first line becomes the longest.
            // The best break is there or one word before.
            var low = 1;
            var high = part.Length - count + 1;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (Split(part[..middle], 1).Longest >= Split(part[middle..], count - 1).Longest)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            var best = BreakAfter(part, low);
            if (low > 1 && BreakAfter(part, low - 1) is var earlier && earlier.Longest < best.Longest)
            {
                best = earlier;
            }

            return best;

            (ImmutableArray<string> Lines, double Longest) BreakAfter(ReadOnlySpan<Range> part, int first)
            {
                var start = Split(part[..first], 1);
                var rest = Split(part[first..], count - 1);
                return ([.. start.Lines, .. rest.Lines], Math.Max(start.Longest, rest.Longest));
            }
        }
    }

    /// <summary>Finds the parts between spaces. No other character, such as a no-break space, separates them.</summary>
    private static ReadOnlySpan<Range> FindWords(string title)
    {
        var words = new List<Range>();
        var start = 0;
        for (var i = 0; i <= title.Length; i++)
        {
            if (i < title.Length && !IsBreak(i))
            {
                continue;
            }

            if (i > start)
            {
                words.Add(start..i);
            }

            start = i + 1;
        }

        return words.ToArray();

        // A combining mark after a space is drawn on the space, so the two stay together.
        bool IsBreak(int index) => title[index] == ' '
            && (index + 1 == title.Length || CharUnicodeInfo.GetUnicodeCategory(title, index + 1)
                is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark));
    }
}
