// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>
/// The layout of text, for plain text and for a terminal. A terminal can add styles and a width. Without them the two are the
/// same.
/// </summary>
/// <param name="output">Gets the text.</param>
/// <param name="options">The culture and the limits.</param>
/// <param name="terminal">What the output can show.</param>
/// <param name="figures">Saves each figure, or <see langword="null"/> to write only its title and description.</param>
internal sealed class TextLayout(TextWriter output, ContentOptions options, TerminalSettings terminal, FigureFiles? figures = null)
{
    private const string CodeIndent = "    ";
    private const int TabStop = 8;

    private bool _hasText;

    public void WriteBlock(Block block)
    {
        switch (block)
        {
            case HeadingBlock heading:
                StartBlock();
                WriteHeading(heading);
                break;
            case ParagraphBlock paragraph:
                StartBlock();
                foreach (var line in paragraph.Lines)
                {
                    WriteText(line);
                }

                break;
            case ListBlock list:
                WriteList(list);
                break;
            case CodeBlock code:
                StartBlock();
                WriteCode(code);
                break;
            case EquationBlock { Equation: var equation }:
                StartBlock();
                WriteText(equation.ToString());
                break;
            case CalloutBlock callout:
                StartBlock();
                WriteText(RichText.Strong(callout.Kind + ":") + " " + callout.Text);
                break;
            case TableBlock table:
                StartBlock();
                WriteTable(table);
                break;
            case ImageBlock image:
                WriteImage(image);
                break;
            case RawBlock raw:
                foreach (var other in raw.Alternatives())
                {
                    WriteBlock(other);
                }

                break;
        }
    }

    public void WriteParagraphLine(RichText line, bool isFirst)
    {
        if (isFirst)
        {
            StartBlock();
        }

        WriteText(line);
    }

    /// <summary>Leaves a blank line after what came before.</summary>
    private void StartBlock()
    {
        if (_hasText)
        {
            output.WriteLine();
        }

        _hasText = true;
    }

    private void WriteText(RichText text) => Show(text).WriteLines(output, terminal.Width);

    private void WriteHeading(HeadingBlock heading)
    {
        var title = Show(heading.Text, heading.Level is 1 ? TerminalStyles.Bold | TerminalStyles.Underline : TerminalStyles.Bold);
        title.WriteLines(output, terminal.Width);
        if (!terminal.UsesEscapes)
        {
            var width = Math.Min(title.Width, terminal.Width ?? int.MaxValue);
            output.WriteLine(new string(heading.Level is 1 ? '=' : '-', width));
        }
    }

    private void WriteImage(ImageBlock image)
    {
        // The figure can fail, so save it before the output gets any part of its block.
        string? path = null, problem = null;
        _ = figures?.TrySave(image, out path, out problem);
        StartBlock();
        if (image.Title is { } name)
        {
            WriteText(RichText.Strong(name));
        }

        WriteText(image.Description);
        if (path is not null)
        {
            WritePath(path);
        }
        else if (problem is not null)
        {
            WriteText($"The figure could not be saved. {problem}");
        }
    }

    /// <summary>
    /// Writes the path of a saved file on one line, also if the line is too long. A line break would become part of a copy of the
    /// path. The path is the text of the link, because a program cannot find out whether the terminal shows links. Without a link,
    /// a path that the output cannot show as it is gives way to its address, which still leads to the file.
    /// </summary>
    private void WritePath(string path)
    {
        var shown = Show(path);
        var address = LinkAddress.OfSavedFile(path, OperatingSystem.IsWindows());

        // The sequence for a link: https://gist.github.com/egmontkob/eb114294efbcd5adb1944c9f3cb5feda. The address is ASCII and
        // has no control character.
        output.WriteLine(
            address is null ? shown
            : terminal.UsesEscapes ? $"\e]8;;{address}\e\\{shown}\e]8;;\e\\"
            : shown == path ? shown : address);
    }

    private void WriteList(ListBlock list)
    {
        if (list.Items.IsEmpty)
        {
            return;
        }

        StartBlock();
        for (var index = 0; index < list.Items.Length; index++)
        {
            var mark = list.Kind is ListKind.Bulleted ? "- " : string.Create(CultureInfo.InvariantCulture, $"{index + 1}. ");
            Show(list.Items[index]).WriteLines(output, terminal.Width, mark);
        }
    }

    private void WriteCode(CodeBlock code)
    {
        foreach (var line in LineBreaks.Split(LineBreaks.TrimLast(code.Text)))
        {
            // A tab keeps its meaning in code. No line ends with the spaces that indent it.
            var text = DisplayText.Message(output.Encoding, line, terminal.Encoding);
            StyledText shown = terminal.Width is null ? text : ExpandTabs(text);
            shown.WriteLines(output, terminal.Width, line.Length is 0 ? "" : CodeIndent, keepsSpaces: true);
        }
    }

    /// <summary>Puts spaces in place of each tab, up to where a terminal would go, so that the text has a known width.</summary>
    private static string ExpandTabs(string text)
    {
        if (!text.Contains('\t', StringComparison.Ordinal))
        {
            return text;
        }

        var expanded = new StringBuilder(text.Length);
        var column = CodeIndent.Length;
        var parts = text.Split('\t');
        for (var index = 0; index < parts.Length; index++)
        {
            if (index > 0)
            {
                var spaces = TabStop - (column % TabStop);
                _ = expanded.Append(' ', spaces);
                column += spaces;
            }

            _ = expanded.Append(parts[index]);
            column += DisplayText.Width(parts[index]);
        }

        return expanded.ToString();
    }

    private void WriteTable(TableBlock table)
    {
        TableText.Write(
            new TextTable
            {
                Title = table.Title is { } title ? Show(title, TerminalStyles.Bold) : default(StyledText?),
                Headings = [.. table.Columns.Select(column => Show(column.Text))],
                AlignsEnd = [.. table.Columns.Select(column => column.Alignment is CellAlignment.End)],
                Rows = [.. table.Rows.Select(row => (StyledText[])[.. row.Select(cell => Show(cell))])],
                Omitted = table.Omitted is { } omitted ? (omitted.Index, Show(TableNotes.Omitted(omitted, options))) : null,
                Notes = [.. table.Notes.Select(note => Show(note))],
                RoundedNote = table.RoundedDigits is { } digits
                    ? (first, last) => table.SaysRounded(first, last) ? Show(TableNotes.Rounded(digits, options)) : default(StyledText?)
                    : null,
                EmptyMessage = table.EmptyText is { } text ? Show(text) : default(StyledText?),
                DroppedColumns = table.CanDropColumns ? (count, total, isTooWide) => Show(TableNotes.Dropped(count, total, isTooWide, options)) : null,
                MissingColumns = table.MissingColumns,
                MostColumns = options.MaxColumns ?? int.MaxValue,
            },
            output,
            terminal.Width);
    }

    /// <summary>The text as this output can show it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">The style of the whole text on a terminal, which its parts add to.</param>
    private StyledText Show(RichText text, TerminalStyles style = TerminalStyles.None)
    {
        if (!terminal.UsesEscapes || (style is TerminalStyles.None && text.Runs.All(run => Style(run) is TerminalStyles.None)))
        {
            return string.Concat(text.Runs.Select(run => Show(run) + Show(Address(run))));
        }

        var shown = new StringBuilder();
        var parts = new List<(int Length, TerminalStyles Style)>();
        foreach (var run in text.Runs)
        {
            Add(Show(run), style | Style(run));
            Add(Show(Address(run)), style);
        }

        return new StyledText(shown.ToString(), [.. parts]);

        void Add(string part, TerminalStyles partStyle)
        {
            if (part.Length > 0)
            {
                _ = shown.Append(part);
                parts.Add((part.Length, partStyle));
            }
        }
    }

    private string Show(TextRun run) => DisplayText.Of(run, output.Encoding, terminal.Encoding);

    private string Show(string text) => DisplayText.In(output.Encoding, DisplayText.Escape(text), terminal.Encoding);

    // A terminal need not support italic, so stressed text is underlined, as it was on a typewriter.
    private static TerminalStyles Style(TextRun run) => run.Style switch
    {
        _ when run.Equation is not null => TerminalStyles.None,
        RunStyle.Strong => TerminalStyles.Bold,
        RunStyle.Emphasis => TerminalStyles.Underline,
        _ => TerminalStyles.None,
    };

    // Without its address, a link in text would lose what it points to.
    private static string Address(TextRun run) =>
        run.Target is { } target && target.OriginalString != run.Text ? $" ({target.OriginalString})" : "";
}
