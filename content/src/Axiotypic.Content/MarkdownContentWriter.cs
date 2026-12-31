// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Content;

/// <summary>Writes Markdown that GitHub and Quarto both read.</summary>
/// <remarks>
/// <para>
/// <b>Text</b> is escaped for its place in Markdown, such as a heading or table cell. A character that could act on a terminal,
/// or that reverses the direction of the text, shows as an escape such as <c>\u001B</c>. A browser shows several spaces in a row
/// as one. In a GitHub comment, an issue number can still become a link.
/// </para>
/// <para>
/// <b>Images</b> become files in the directory of <see cref="Images"/>. Without one, an image shows its title and description.
/// </para>
/// <para>
/// <b>Markup.</b> A <see cref="RawBlock"/> of the type <c>text/markdown</c> is written without escaping. Use only trusted markup.
/// </para>
/// </remarks>
public sealed class MarkdownContentWriter : ContentWriter
{
    private bool _hasText;
    private ListKind? _openList;
    private ImageFiles? _files;

    /// <param name="output">Gets the Markdown. Its <see cref="TextWriter.NewLine"/> ends each line.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    public MarkdownContentWriter(TextWriter output, ContentOptions? options = null)
        : base(output, options)
    {
    }

    /// <summary>
    /// Where the images go, or <see langword="null"/> to write descriptions in their place. The name of each file comes from the
    /// title of its image. A document that gives two images one title gets two files.
    /// </summary>
    public ImageFolder? Images { get; init; }

    /// <summary>Where the images wait until the document is complete, or <see langword="null"/> to save each at once.</summary>
    private PendingFiles? Files { get; init; }

    /// <summary>
    /// Saves a Markdown document to a file. The file, and each image, takes the place of any old one only after
    /// <paramref name="write"/> returns. If something fails before then, the old files stay as they were.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="write">Writes the document. The writer is of no use after it returns.</param>
    /// <param name="images">Where the images go, or <see langword="null"/> to write descriptions in their place.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <remarks>
    /// The file is in UTF-8, and each line ends with <c>\n</c> on every system. On Linux and macOS it keeps the permissions of the
    /// old one.
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or a file cannot be replaced.</exception>
    public static void Save(string path, Action<MarkdownContentWriter> write, ImageFolder? images = null, ContentOptions? options = null) =>
        SavedDocument.Save(path, write, (output, files) => new MarkdownContentWriter(output, options) { Images = images, Files = files });

    /// <summary>
    /// Saves a Markdown document as <see cref="Save"/> does, and says which image files it uses. You can then delete the images that
    /// only an earlier document used.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="write">Writes the document. The writer is of no use after it returns.</param>
    /// <param name="images">Where the images go.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <returns>
    /// The path of each image file, in the order of the document. A path starts with <see cref="ImageFolder.Directory"/> as you gave
    /// it, so it equals the one from <see cref="System.IO.Directory.GetFiles(string)"/> for that directory. It is empty if the
    /// document has no images, and the directory then need not exist.
    /// </returns>
    /// <remarks>
    /// This never deletes a file. The paths do not include a file that only a <see cref="RawBlock"/> links to.
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or a file cannot be replaced.</exception>
    public static ImmutableArray<string> SaveWithImages(string path, Action<MarkdownContentWriter> write, ImageFolder images, ContentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(images);
        MarkdownContentWriter? document = null;
        SavedDocument.Save(
            path, write, (output, files) => document = new MarkdownContentWriter(output, options) { Images = images, Files = files });
        return [.. (document?._files?.Names ?? []).Select(name => Path.Combine(images.Directory, name))];
    }

    /// <summary>Writes one value as Markdown. An image shows its title and description.</summary>
    /// <param name="value">The value. A <see langword="null"/> gives no text.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <returns>The Markdown. Each line ends with <c>\n</c> on every system.</returns>
    public static string Render(object? value, ContentOptions? options = null)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new MarkdownContentWriter(output, options))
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
                StartBlock();
                Output.WriteLine($"{new string('#', heading.Level)} {MarkdownText.Of(heading.Text, Output.Encoding, MarkdownPlace.Heading)}".TrimEnd());
                break;
            case ParagraphBlock paragraph:
                WriteParagraphs(paragraph.Lines);
                break;
            case ListBlock list:
                WriteList(list);
                break;
            case CodeBlock code:
                StartBlock();
                WriteCode(code);
                break;
            case CalloutBlock callout:
                StartBlock();
                Output.WriteLine($"> {Text(RichText.Strong(callout.Kind + ":") + " " + callout.Text)}");
                break;
            case TableBlock table:
                WriteTable(table);
                break;
            case ImageBlock image:
                WriteImage(image);
                break;
            case RawBlock raw:
                WriteRaw(raw);
                break;
        }
    }

    private string Text(RichText text) => MarkdownText.Of(text, Output.Encoding);

    /// <summary>Leaves a blank line after what came before.</summary>
    private void StartBlock()
    {
        if (_hasText)
        {
            Output.WriteLine();
        }

        (_hasText, _openList) = (true, null);
    }

    /// <summary>Writes lines with a hard break between them. An empty line cannot stand in a paragraph, so it starts another.</summary>
    private void WriteParagraphs(IEnumerable<RichText> lines)
    {
        var isOpen = false;
        foreach (var line in lines)
        {
            if (line.Runs.IsEmpty)
            {
                End();
                continue;
            }

            if (isOpen)
            {
                Output.WriteLine('\\');
            }
            else
            {
                StartBlock();
            }

            Output.Write(Text(line));
            isOpen = true;
        }

        End();

        void End()
        {
            if (isOpen)
            {
                Output.WriteLine();
                isOpen = false;
            }
        }
    }

    private void WriteList(ListBlock list)
    {
        if (list.Items.IsEmpty)
        {
            return;
        }

        // Two lists of one kind would become one list, so a comment keeps them apart.
        if (_openList == list.Kind)
        {
            StartBlock();
            Output.WriteLine("<!-- -->");
        }

        StartBlock();
        for (var index = 0; index < list.Items.Length; index++)
        {
            var mark = list.Kind is ListKind.Bulleted ? "-" : string.Create(CultureInfo.InvariantCulture, $"{index + 1}.");
            Output.WriteLine($"{mark} {Text(list.Items[index])}".TrimEnd());
        }

        _openList = list.Kind;
    }

    private void WriteCode(CodeBlock code)
    {
        var text = DisplayText.Message(Output.Encoding, code.Text);
        if (MarkdownText.HasShortcode(text))
        {
            // Quarto would replace part of the code. It does not look for the reference that stands for the sign.
            Output.Write("<pre><code>");
            Output.Write(string.Join(Output.NewLine, CodeText.Lines(HtmlText.Encode(text, Output.Encoding))));
            Output.WriteLine("</code></pre>");
            return;
        }

        var fence = new string('`', Math.Max(3, LongestRun(text, '`') + 1));
        Output.WriteLine(fence + CodeText.Language(code));
        foreach (var line in CodeText.Lines(text))
        {
            Output.WriteLine(line);
        }

        Output.WriteLine(fence);
    }

    private static int LongestRun(string text, char character)
    {
        var (longest, length) = (0, 0);
        foreach (var next in text)
        {
            length = next == character ? length + 1 : 0;
            longest = Math.Max(longest, length);
        }

        return longest;
    }

    private void WriteTable(TableBlock whole)
    {
        var (table, notes) = TableLimit.Apply(whole, Options);
        if (table.Title is { } title)
        {
            WriteParagraphs([RichText.Strong(title)]);
        }

        if (table.Rows.IsEmpty && table.Omitted is null && table.EmptyText is { } empty)
        {
            WriteParagraphs([empty]);
        }
        else
        {
            StartBlock();
            WriteRow(table.Columns.Select(column => column.Text));
            Output.WriteLine($"| {string.Join(" | ", table.Columns.Select(column => column.Alignment is CellAlignment.End ? "---:" : "---"))} |");
            for (var row = 0; row <= table.Rows.Length; row++)
            {
                if (table.Omitted is { } omitted && omitted.Index == row)
                {
                    WriteRow([RichText.Emphasis(TableNotes.Omitted(omitted, Options).ToString()), .. Enumerable.Repeat(RichText.Empty, table.Columns.Length - 1)]);
                }

                if (row < table.Rows.Length)
                {
                    WriteRow(table.Rows[row]);
                }
            }
        }

        WriteParagraphs(notes);
    }

    private void WriteRow(IEnumerable<RichText> cells) =>
        Output.WriteLine($"| {string.Join(" | ", cells.Select(cell => MarkdownText.Of(cell, Output.Encoding, MarkdownPlace.Cell)))} |");

    private void WriteImage(ImageBlock image)
    {
        // The image can fail, so make and save all of it before the document gets any part of its block.
        var address = Images is { } folder
            ? LinkAddress.OfFile(
                folder.LinkPath,
                (_files ??= new(folder.Directory, pending: Files)).Save(image.Title, image.Source.MediaType is "image/png" ? ".png" : ".svg", image.Source.ToBytes()))
            : null;
        if (image.Title is { Length: > 0 } title)
        {
            WriteParagraphs([RichText.Strong(title)]);
        }

        if (address is null)
        {
            WriteParagraphs([image.Description]);
            return;
        }

        StartBlock();
        Output.WriteLine($"![{MarkdownText.Description(image.Description, Output.Encoding)}]({MarkdownText.Address(address)})");
    }

    private void WriteRaw(RawBlock raw)
    {
        if (!raw.IsOfType("text/markdown"))
        {
            foreach (var other in raw.Alternatives("text/markdown"))
            {
                WriteCore(other);
            }
        }
        else if (raw.Markup.Length > 0)
        {
            StartBlock();
            foreach (var line in CodeText.Lines(raw.Markup))
            {
                Output.WriteLine(line);
            }
        }
    }
}
