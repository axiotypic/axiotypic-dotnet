// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>
/// The dashes under the headings of a Markdown table. If a line of the table is too long, Pandoc and Quarto give each column a
/// share of the page that is its share of the dashes. See https://pandoc.org/MANUAL.html#extension-pipe_tables.
/// </summary>
internal static class ColumnDashes
{
    // Pandoc's default for --columns. It counts the source of a line, with its pipes, escapes and addresses of links.
    private const int LongestLine = 72;

    // Room for the space that every format leaves around the text of a cell.
    private const int Padding = 2;

    /// <summary>Whether Pandoc reads the widths of the columns from the dashes.</summary>
    /// <param name="lines">The source of the headings and of each row.</param>
    public static bool Matter(IEnumerable<string> lines) => lines.Any(line => DisplayText.Width(line) > LongestLine);

    /// <summary>
    /// Finds widths that fit on a line, at which the longest text of any column wraps to as few lines as possible. Each column has
    /// room for its longest word. If the words do not fit side by side, the longest of them get less than they need.
    /// </summary>
    /// <param name="rows">The text that each cell shows, with the headings.</param>
    /// <param name="columns">The number of columns.</param>
    public static int[] Count(IEnumerable<IEnumerable<string>> rows, int columns)
    {
        var (texts, words) = (new int[columns], new int[columns]);
        foreach (var row in rows)
        {
            foreach (var (column, text) in row.Index())
            {
                texts[column] = Math.Max(texts[column], DisplayText.Width(text));
                words[column] = Math.Max(words[column], DisplayText.LongestWord(text));
            }
        }

        var available = LongestLine - (Padding * columns);
        var limit = TableText.ColumnLimit(words, new int[columns], available);

        // The total never increases with the number of lines. Find the smallest number that fits.
        var (fewest, most) = (1, Math.Max(1, texts.Max()));
        while (fewest < most)
        {
            var lines = fewest + ((most - fewest) / 2);
            if (Enumerable.Range(0, columns).Sum(column => (long)Width(column, lines)) <= available)
            {
                most = lines;
            }
            else
            {
                fewest = lines + 1;
            }
        }

        return [.. Enumerable.Range(0, columns).Select(column => Width(column, fewest) + Padding)];

        int Width(int column, int lines) => Math.Max(Math.Min(words[column], limit), (int)Math.Ceiling((double)texts[column] / lines));
    }
}
