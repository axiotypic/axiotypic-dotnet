// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;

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
        if (whole.Fits)
        {
            return whole;
        }

        var words = FindWords(title);
        if (IsFarTooLong(title, words, length, room, text))
        {
            return whole;
        }

        var search = new Search(title, words, text);
        var tried = whole;

        // One line can fit without the spaces around the title.
        for (var count = 1; count <= Math.Min(MaxLines, words.Length); count++)
        {
            // Some numbers of lines can have no breaks that leave only lines that can be drawn.
            var (lines, longest) = search.Split(count);
            if (longest <= tried.Need)
            {
                tried = new(lines, longest, count, longest <= room);
            }

            if (tried.Fits)
            {
                return tried;
            }
        }

        // One line keeps a title that fails from causing other faults.
        return tried with { Lines = whole.Lines };
    }

    /// <summary>Returns the length of the longest line when a text takes at most this many lines and is as narrow as it can be.</summary>
    /// <param name="text">The text, which is not blank.</param>
    /// <param name="maxLines">The most lines.</param>
    /// <param name="pageWidth">The width of the page. A text that is far longer counts as one line.</param>
    /// <param name="measurer">Measures each line.</param>
    public static double MeasureNarrowest(string text, int maxLines, double pageWidth, TextMeasurer measurer)
    {
        var length = measurer.Measure(text);
        var words = FindWords(text);
        if (IsFarTooLong(text, words, length, pageWidth, measurer))
        {
            return length;
        }

        var search = new Search(text, words, measurer);
        for (var count = 1; count <= Math.Min(maxLines, words.Length); count++)
        {
            length = Math.Min(length, search.Split(count).Longest);
        }

        return length;
    }

    /// <summary>Breaks a text into the fewest lines that fit a width from <see cref="MeasureNarrowest"/>.</summary>
    public static ImmutableArray<string> BreakToFit(string text, double width, TextMeasurer measurer)
    {
        if (measurer.Measure(text) > width)
        {
            var words = FindWords(text);
            var search = new Search(text, words, measurer);
            for (var count = 1; count <= Math.Min(MaxLines, words.Length); count++)
            {
                var (lines, longest) = search.Split(count);
                if (longest <= width)
                {
                    return lines;
                }
            }
        }

        return [text];
    }

    /// <summary>Returns the largest number of lines that can change the width of a text.</summary>
    public static int CountUsefulLines(string text) => Math.Min(MaxLines, FindWords(text).Length);

    /// <summary>Returns whether no breaks can make a text fit, by a margin that is safe for kerning.</summary>
    /// <remarks>
    /// The parts of such a text are not measured, because the cost of that grows faster than the text. Three lines leave out the
    /// spaces at both ends and in two gaps, so only the rest counts.
    /// </remarks>
    private static bool IsFarTooLong(string title, Range[] words, double length, double room, TextMeasurer text)
    {
        var limit = 2 * MaxLines * room;
        return !(length <= limit) && !(text.Measure(RemoveWidestGaps(title, words)) <= limit);
    }

    /// <summary>Returns the title without the spaces at its ends and in its two widest gaps.</summary>
    private static string RemoveWidestGaps(string title, Range[] words)
    {
        var breaks = Enumerable.Range(1, words.Length - 1)
            .OrderByDescending(i => words[i].Start.Value - words[i - 1].End.Value).Take(MaxLines - 1).Order().ToArray();
        var result = new StringBuilder();
        var first = 0;
        foreach (var next in breaks.Append(words.Length))
        {
            result.Append(title[words[first].Start..words[next - 1].End]);
            first = next;
        }

        return result.ToString();
    }

    /// <summary>Finds the breaks that make the longest line as short as possible.</summary>
    private sealed class Search(string title, Range[] words, TextMeasurer text)
    {
        private bool _failed;

        /// <summary>Returns the lines and the length of the longest, which is infinite if no breaks leave only lines that can be drawn.</summary>
        public (ImmutableArray<string> Lines, double Longest) Split(int count)
        {
            _failed = false;
            var best = SplitByLength(0, count);

            // A line that cannot be drawn has no length to compare, so it can lead that search past the best breaks.
            return _failed ? TryAll(0, count, double.PositiveInfinity) : best;
        }

        private (ImmutableArray<string> Lines, double Longest) SplitByLength(int start, int count)
        {
            if (count == 1)
            {
                return ([Line(start, words.Length)], Measure(start, words.Length));
            }

            // More words make the first line longer and the rest shorter. Find where the first line becomes the longest.
            // The best break is there or one word before.
            var low = start + 1;
            var high = words.Length - count + 1;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (Measure(start, middle) >= SplitByLength(middle, count - 1).Longest)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            var best = BreakAt(low);
            if (low > start + 1 && BreakAt(low - 1) is var earlier && earlier.Longest < best.Longest)
            {
                best = earlier;
            }

            return best;

            (ImmutableArray<string> Lines, double Longest) BreakAt(int next)
            {
                var (lines, longest) = SplitByLength(next, count - 1);
                return ([Line(start, next), .. lines], Math.Max(Measure(start, next), longest));
            }
        }

        /// <summary>Tries every break that can give lines shorter than the limit.</summary>
        private (ImmutableArray<string> Lines, double Longest) TryAll(int start, int count, double limit)
        {
            (ImmutableArray<string> Lines, double Longest) best = ([], double.PositiveInfinity);
            if (count == 1)
            {
                var length = Measure(start, words.Length);
                return length < limit ? ([Line(start, words.Length)], length) : best;
            }

            for (var next = start + 1; next <= words.Length - count + 1; next++)
            {
                var length = Measure(start, next);
                if (double.IsPositiveInfinity(length))
                {
                    continue;
                }

                if (length >= limit)
                {
                    break;
                }

                var (lines, longest) = TryAll(next, count - 1, limit);
                if (longest < limit)
                {
                    limit = Math.Max(length, longest);
                    best = ([Line(start, next), .. lines], limit);
                }
            }

            return best;
        }

        private string Line(int start, int end) => title[words[start].Start..words[end - 1].End];

        private double Measure(int start, int end)
        {
            var length = text.MeasureDrawable(Line(start, end));
            _failed |= double.IsPositiveInfinity(length);
            return length;
        }
    }

    /// <summary>Finds the parts between spaces. No other character, such as a no-break space, separates them.</summary>
    private static Range[] FindWords(string title)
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

        return [.. words];

        // A combining mark after a space is drawn on the space, so the two stay together.
        bool IsBreak(int index) => title[index] == ' '
            && (index + 1 == title.Length || CharUnicodeInfo.GetUnicodeCategory(title, index + 1)
                is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark));
    }
}
