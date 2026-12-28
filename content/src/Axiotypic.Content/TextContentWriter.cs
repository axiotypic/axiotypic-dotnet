// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Content;

/// <summary>Writes plain text, for a log, a test or <see cref="object.ToString"/>.</summary>
/// <remarks>
/// A blank line comes between two blocks. Nothing wraps, because the output has no width. A character that could act on a
/// terminal, or that reverses the direction of the text, shows as an escape such as <c>\u001B</c>. An image shows its title and
/// description, and a link shows its address after its text.
/// </remarks>
public sealed class TextContentWriter : ContentWriter
{
    private bool _hasText;

    /// <param name="output">Gets the text. Its <see cref="TextWriter.NewLine"/> ends each line.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    public TextContentWriter(TextWriter output, ContentOptions? options = null)
        : base(output, options)
    {
    }

    /// <summary>Writes one value as text.</summary>
    /// <param name="value">The value. A <see langword="null"/> gives no text.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <returns>The text. Each line ends with <c>\n</c> on every system.</returns>
    public static string Render(object? value, ContentOptions? options = null)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new TextContentWriter(output, options))
        {
            writer.Write(value);
        }

        return output.ToString();
    }

    /// <inheritdoc/>
    protected override void WriteCore(Block block)
    {
        switch (block)
        {
            case HeadingBlock heading:
                var title = Show(heading.Text);
                StartBlock();
                Output.WriteLine(title);
                Output.WriteLine(new string(heading.Level is 1 ? '=' : '-', DisplayText.Width(title)));
                break;
            case ParagraphBlock paragraph:
                StartBlock();
                foreach (var line in paragraph.Lines)
                {
                    Output.WriteLine(Show(line));
                }

                break;
            case ListBlock list:
                WriteList(list);
                break;
            case CodeBlock code:
                StartBlock();
                foreach (var line in LineBreaks.Split(LineBreaks.TrimLast(code.Text)))
                {
                    // A tab keeps its meaning in code. No line ends with the spaces that indent it.
                    Output.WriteLine(line.Length is 0 ? "" : "    " + DisplayText.Message(Output.Encoding, line));
                }

                break;
            case CalloutBlock callout:
                StartBlock();
                Output.WriteLine($"{callout.Kind}: {Show(callout.Text)}");
                break;
            case TableBlock table:
                StartBlock();
                WriteTable(table);
                break;
            case ImageBlock image:
                StartBlock();
                if (image.Title is { } name)
                {
                    Output.WriteLine(Show(name));
                }

                Output.WriteLine(Show(image.Description));
                break;
            case RawBlock raw:
                foreach (var other in raw.Otherwise.Blocks)
                {
                    WriteCore(other);
                }

                break;
        }
    }

    private protected override void WriteParagraphLine(RichText line, bool isFirst)
    {
        if (isFirst)
        {
            StartBlock();
        }

        Output.WriteLine(Show(line));
    }

    private protected override void WriteParagraphEnd()
    {
    }

    /// <summary>Leaves a blank line after what came before.</summary>
    private void StartBlock()
    {
        if (_hasText)
        {
            Output.WriteLine();
        }

        _hasText = true;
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
            Output.WriteLine(mark + Show(list.Items[index]));
        }
    }

    private void WriteTable(TableBlock table)
    {
        var notes = table.Notes.Select(Show);
        if (table.RoundedDigits is { } digits)
        {
            notes = notes.Append(Show(TableNotes.Rounded(digits, Options)));
        }

        TableText.Write(
            new TextTable
            {
                Title = table.Title is { } title ? Show(title) : null,
                Headings = [.. table.Columns.Select(column => Show(column.Text))],
                AlignsEnd = [.. table.Columns.Select(column => column.Alignment is CellAlignment.End)],
                Rows = [.. table.Rows.Select(row => (string[])[.. row.Select(Show)])],
                Omitted = table.Omitted is { } omitted ? (omitted.Index, Show(TableNotes.Omitted(omitted, Options))) : null,
                Notes = [.. notes],
                EmptyMessage = table.EmptyText is { } text ? Show(text) : null,
            },
            Output,
            width: null);
    }

    /// <summary>The text as this output can show it.</summary>
    private string Show(RichText text) => DisplayText.In(Output.Encoding, DisplayText.Escape(string.Concat(text.Runs.Select(Show))));

    // Without its address, a link in plain text would lose what it points to.
    private static string Show(TextRun run) =>
        run.Target is { } target && target.OriginalString != run.Text ? $"{run.Text} ({target.OriginalString})" : run.Text;
}
