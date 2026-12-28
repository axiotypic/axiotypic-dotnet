// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Content;

/// <summary>
/// Text that is ready to show: its characters are escaped, and the output has each of them. The styles stay apart from the
/// text, so that they take no part in its width and no value can hold one.
/// </summary>
internal readonly struct StyledText
{
    // Null if no part has a style. Otherwise the parts cover the whole text, in order.
    private readonly (int Length, TerminalStyles Style)[]? _parts;

    public StyledText(string text, (int Length, TerminalStyles Style)[]? parts = null) => (Text, _parts) = (text, parts);

    public string Text { get; }

    /// <summary>How many columns the text takes.</summary>
    public int Width => DisplayText.Width(Text);

    public static implicit operator StyledText(string text) => new(text);

    /// <summary>Divides the text as <see cref="DisplayText.Wrap"/> does. Each part keeps its style.</summary>
    /// <param name="width">The most columns that a line can take.</param>
    /// <param name="keepsSpaces">Whether a line breaks only where it is full, so that no space is lost.</param>
    public IReadOnlyList<StyledText> Wrap(int width, bool keepsSpaces = false)
    {
        var ranges = DisplayText.WrapRanges(Text, width, keepsSpaces);
        var lines = new StyledText[ranges.Count];
        var (part, partStart) = (0, 0);
        for (var line = 0; line < lines.Length; line++)
        {
            var (start, length) = ranges[line].GetOffsetAndLength(Text.Length);
            if (_parts is null)
            {
                lines[line] = new(Text.Substring(start, length));
                continue;
            }

            // The lines are in order, so each search starts where the last one ended.
            while (part < _parts.Length && partStart + _parts[part].Length <= start)
            {
                partStart += _parts[part++].Length;
            }

            var parts = new List<(int Length, TerminalStyles Style)>();
            var (next, nextStart) = (part, partStart);
            for (var position = start; position < start + length; next++)
            {
                nextStart += _parts[next].Length;
                var end = Math.Min(nextStart, start + length);
                parts.Add((end - position, _parts[next].Style));
                position = end;
            }

            lines[line] = new(Text.Substring(start, length), [.. parts]);
        }

        return lines;
    }

    /// <summary>The text with an escape sequence before and after each part that has a style.</summary>
    public string ToTerminal()
    {
        if (_parts is null)
        {
            return Text;
        }

        var written = new StringBuilder();
        var start = 0;
        foreach (var (length, style) in _parts)
        {
            // Each style ends on its own. A full reset would also end a color that the program chose for its output.
            var (on, off) = style switch
            {
                TerminalStyles.None => ("", ""),
                TerminalStyles.Bold => ("\e[1m", "\e[22m"),
                TerminalStyles.Underline => ("\e[4m", "\e[24m"),
                _ => ("\e[1;4m", "\e[22;24m"),
            };
            _ = written.Append(on).Append(Text, start, length).Append(off);
            start += length;
        }

        return written.ToString();
    }

    /// <summary>Writes the text as one line, or as several if a width limits them.</summary>
    /// <param name="output">Gets the lines.</param>
    /// <param name="width">The most columns that a line can take, or <see langword="null"/> for no limit.</param>
    /// <param name="mark">What comes before the text, in ASCII. The other lines start with spaces in its place.</param>
    /// <param name="keepsSpaces">Whether a line breaks only where it is full, so that no space is lost.</param>
    public void WriteLines(TextWriter output, int? width, string mark = "", bool keepsSpaces = false)
    {
        foreach (var line in width is { } limit ? Wrap(Math.Max(1, limit - mark.Length), keepsSpaces) : [this])
        {
            // One call for each line keeps it whole when another thread also writes to the console.
            output.WriteLine(mark + line.ToTerminal());
            mark = mark.Length is 0 ? mark : new string(' ', mark.Length);
        }
    }
}
