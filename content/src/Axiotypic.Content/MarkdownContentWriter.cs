// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.ComponentModel;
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
/// <b>Equations</b> become TeX between dollar signs, <c>$...$</c> in a sentence and <c>$$...$$</c> on their own line. GitHub does
/// not draw an equation inside a link, and shows its TeX. No command for <c>$</c>, <c>%</c>, <c>&amp;</c> or <c>#</c> works in
/// every reader of Markdown, so text in an equation gets a similar sign.
/// </para>
/// <para>
/// <b>Images</b> become files in the directory of <see cref="Images"/>. Without one, an image shows its title and description.
/// </para>
/// <para>
/// <b>Callouts</b> are quotations, unless <see cref="Callouts"/> chooses the form of GitHub or of Quarto.
/// </para>
/// <para>
/// <b>Tables.</b> If a line of a table is longer than 72 characters, the number of dashes under each heading depends on the text of
/// the column. Pandoc and Quarto read the widths of the columns from them. GitHub ignores the number.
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

    /// <summary>
    /// The form of each note and warning. The default is <see cref="CalloutForm.Quotation"/>, which GitHub and Quarto both show.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of those of <see cref="CalloutForm"/>.</exception>
    public CalloutForm Callouts
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)value, (uint)CalloutForm.Quarto, nameof(value));
            field = value;
        }
    }

    /// <summary>Where the images wait until the document is complete, or <see langword="null"/> to save each at once.</summary>
    private PendingFiles? Files { get; init; }

    /// <summary>
    /// The full path of the directory of <see cref="Images"/>, or <see langword="null"/> to find it at the first image. The program
    /// can change its current directory while a function waits, and the images must stay beside the document.
    /// </summary>
    private string? ImageDirectory { get; init; }

    /// <summary>
    /// Saves a Markdown document to a file. The file, and each image, takes the place of any old one only after
    /// <paramref name="write"/> returns. If something fails before then, the old files stay as they were. If a file cannot take its
    /// place, the old document and its images come back.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="write">Writes the document. The writer is of no use after it returns.</param>
    /// <param name="images">Where the images go, or <see langword="null"/> to write descriptions in their place.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <param name="callouts">The form of each note and warning.</param>
    /// <remarks>
    /// <para>
    /// The file is in UTF-8, and each line ends with <c>\n</c> on every system. On Linux and macOS it keeps the permissions of the
    /// old one.
    /// </para>
    /// <para>
    /// The images take their places one at a time, and the document takes its place last. Someone who reads the old document at that
    /// moment can see a new image in it, or find one missing. If the program is stopped from outside then, the old document stays
    /// like that. To avoid both, give each run a new directory in <paramref name="images"/>. An old image that cannot come back
    /// after an error stays beside its place, under a name that ends in <c>.tmp</c>.
    /// </para>
    /// <para>
    /// Finish one save before you start another with the same directory of images, in this program or in any other. If two overlap
    /// and one fails, it can bring back old images over those of the other. A new directory for each run avoids that too.
    /// </para>
    /// <para>
    /// <b>No async lambda.</b> The document is complete when <paramref name="write"/> returns. C# accepts an <c>async</c> lambda here,
    /// but it returns at its first <c>await</c> that has to wait. The file then has only what came before, and an error after it can
    /// end the program. Get the data before you call this method, or use <see cref="SaveAsync"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The form of a callout is not one of those of <see cref="CalloutForm"/>.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or a file cannot be replaced.</exception>
    public static void Save(
        string path,
        Action<MarkdownContentWriter> write,
        ImageFolder? images = null,
        ContentOptions? options = null,
        CalloutForm callouts = CalloutForm.Quotation)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)callouts, (uint)CalloutForm.Quarto, nameof(callouts));
        SavedDocument.Save(
            path,
            write,
            (output, files) => new MarkdownContentWriter(output, options) { Images = images, Callouts = callouts, Files = files });
    }

    /// <inheritdoc cref="Save(string, Action{MarkdownContentWriter}, ImageFolder?, ContentOptions?, CalloutForm)"/>
    /// <remarks>This is for programs that were compiled before the form of a callout could be chosen.</remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Save(string path, Action<MarkdownContentWriter> write, ImageFolder? images, ContentOptions? options) =>
        Save(path, write, images, options, CalloutForm.Quotation);

    /// <summary>
    /// Saves a Markdown document to a file with a function that can wait for its data. The file, and each image, takes the place of
    /// any old one only after the task from <paramref name="write"/> has completed. If something fails before then, the old files stay
    /// as they were. If a file cannot take its place, the old document and its images come back.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="write">Writes the document. The writer is of no use after the task completes.</param>
    /// <param name="images">Where the images go, or <see langword="null"/> to write descriptions in their place.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <param name="callouts">The form of each note and warning.</param>
    /// <param name="cancellationToken">
    /// Goes to <paramref name="write"/>. If it is canceled before the files take their places, the old files stay.
    /// </param>
    /// <returns>A task that completes when the new files are in their places.</returns>
    /// <remarks>
    /// <para>
    /// This method awaits the task before it ends the document, so C# and F# can both wait for data in the middle of one. After an
    /// error, the task has the exception that <paramref name="write"/> threw.
    /// </para>
    /// <para>
    /// Only an <c>await</c> in your function frees the thread. Each call to the writer does all of its work before it returns, and
    /// this method blocks a thread while it ends the document and moves each file to its place. Let one call to the writer end before
    /// you make the next.
    /// </para>
    /// <para>
    /// A cancellation does not interrupt <paramref name="write"/>. The function gets the token and passes it to what it awaits. If
    /// it ignores the token, this method still waits for it, and then discards the document. Once the first file starts to take its
    /// place, a cancellation has no effect.
    /// </para>
    /// <para>
    /// The files have the same form as those of <see cref="Save(string, Action{MarkdownContentWriter}, ImageFolder?, ContentOptions?, CalloutForm)"/>,
    /// and take their places in the same order. Its remarks on two saves with one directory of images apply here too. So await one
    /// save before you start the next.
    /// </para>
    /// <para>
    /// A relative path, also that of the images, starts from the current directory at the call. The program can change its current
    /// directory while <paramref name="write"/> waits.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The form of a callout is not one of those of <see cref="CalloutForm"/>.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or a file cannot be replaced.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. The old files stay as they were.</exception>
    public static Task SaveAsync(
        string path,
        Func<MarkdownContentWriter, CancellationToken, Task> write,
        ImageFolder? images = null,
        ContentOptions? options = null,
        CalloutForm callouts = CalloutForm.Quotation,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)callouts, (uint)CalloutForm.Quarto, nameof(callouts));
        var directory = images is null ? null : Path.GetFullPath(images.Directory);
        return SavedDocument.SaveAsync(
            path,
            write,
            (output, files) => new MarkdownContentWriter(output, options)
            {
                Images = images,
                ImageDirectory = directory,
                Callouts = callouts,
                Files = files,
            },
            cancellationToken);
    }

    /// <summary>
    /// Saves a Markdown document as <see cref="Save(string, Action{MarkdownContentWriter}, ImageFolder?, ContentOptions?, CalloutForm)"/>
    /// does, and says which image files it uses. You can then delete the images that only an earlier document used.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="write">Writes the document. The writer is of no use after it returns.</param>
    /// <param name="images">Where the images go.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <param name="callouts">The form of each note and warning.</param>
    /// <returns>
    /// The path of each image file, in the order of the document. A path starts with <see cref="ImageFolder.Directory"/> as you gave
    /// it, so it equals the one from <see cref="System.IO.Directory.GetFiles(string)"/> for that directory. It is empty if the
    /// document has no images, and the directory then need not exist.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This never deletes a file. The paths do not include a file that only a <see cref="RawBlock"/> links to.
    /// </para>
    /// <para>
    /// <b>No async lambda.</b> The document is complete when <paramref name="write"/> returns. C# accepts an <c>async</c> lambda here,
    /// but it returns at its first <c>await</c> that has to wait. The file then has only what came before, and an error after it can
    /// end the program. Get the data before you call this method, or use <see cref="SaveWithImagesAsync"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The form of a callout is not one of those of <see cref="CalloutForm"/>.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or a file cannot be replaced.</exception>
    public static ImmutableArray<string> SaveWithImages(
        string path,
        Action<MarkdownContentWriter> write,
        ImageFolder images,
        ContentOptions? options = null,
        CalloutForm callouts = CalloutForm.Quotation)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)callouts, (uint)CalloutForm.Quarto, nameof(callouts));
        MarkdownContentWriter? document = null;
        SavedDocument.Save(
            path,
            write,
            (output, files) => document = new MarkdownContentWriter(output, options) { Images = images, Callouts = callouts, Files = files });
        return PathsOf(document, images);
    }

    /// <summary>
    /// Saves a Markdown document as <see cref="SaveAsync"/> does, and says which image files it uses. You can then delete the images
    /// that only an earlier document used.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="write">Writes the document. The writer is of no use after the task completes.</param>
    /// <param name="images">Where the images go.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <param name="callouts">The form of each note and warning.</param>
    /// <param name="cancellationToken">
    /// Goes to <paramref name="write"/>. If it is canceled before the files take their places, the old files stay.
    /// </param>
    /// <returns>
    /// A task that completes when the new files are in their places. Its result is the path of each image file, as from
    /// <see cref="SaveWithImages"/>. If the directory in <paramref name="images"/> is relative, so are the paths, and they start from
    /// the current directory at the call.
    /// </returns>
    /// <remarks>
    /// This never deletes a file. The paths do not include a file that only a <see cref="RawBlock"/> links to. The remarks on
    /// <see cref="SaveAsync"/> say what blocks a thread and what a cancellation does.
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The form of a callout is not one of those of <see cref="CalloutForm"/>.</exception>
    /// <exception cref="IOException">The directory does not exist, or a file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or a file cannot be replaced.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. The old files stay as they were.</exception>
    public static Task<ImmutableArray<string>> SaveWithImagesAsync(
        string path,
        Func<MarkdownContentWriter, CancellationToken, Task> write,
        ImageFolder images,
        ContentOptions? options = null,
        CalloutForm callouts = CalloutForm.Quotation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)callouts, (uint)CalloutForm.Quarto, nameof(callouts));
        var directory = Path.GetFullPath(images.Directory);
        MarkdownContentWriter? document = null;
        return PathsAsync(SavedDocument.SaveAsync(
            path,
            write,
            (output, files) => document = new MarkdownContentWriter(output, options)
            {
                Images = images,
                ImageDirectory = directory,
                Callouts = callouts,
                Files = files,
            },
            cancellationToken));

        async Task<ImmutableArray<string>> PathsAsync(Task saved)
        {
            await saved.ConfigureAwait(false);
            return PathsOf(document, images);
        }
    }

    /// <summary>Writes one value as Markdown. An image shows its title and description.</summary>
    /// <param name="value">The value. A <see langword="null"/> gives no text.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <returns>The Markdown. Each line ends with <c>\n</c> on every system.</returns>
    /// <remarks>
    /// An interpolated string becomes a plain one before this method gets it. Its styles and links are then gone, and its numbers
    /// have the culture of the machine in C# or the invariant culture in F#. To keep them, give the same options to both calls:
    /// <c>Render(options.Text($"..."), options)</c> in C#, or <c>Render(options.Format $"...", options)</c> in F#. See
    /// <see cref="ContentOptions.Text(OptionsTextHandler)"/> and <see cref="ContentOptions.Format"/>.
    /// A variable of the type <see cref="FormattableString"/> still has its values, so it needs no such call.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The value is a <see cref="FormattableString"/>, and the content of a value in it does not fit on one line of a paragraph.
    /// </exception>
    /// <exception cref="FormatException">The value is a <see cref="FormattableString"/> with an invalid format.</exception>
    public static string Render(object? value, ContentOptions? options = null)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new MarkdownContentWriter(output, options))
        {
            writer.Write(value);
        }

        return output.ToString();
    }

    /// <summary>The path of each image that a document uses, in its order.</summary>
    private static ImmutableArray<string> PathsOf(MarkdownContentWriter? document, ImageFolder images) =>
        [.. (document?._files?.Names ?? []).Select(name => Path.Combine(images.Directory, name))];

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
            case EquationBlock { Equation: var equation }:
                StartBlock();
                Output.WriteLine($"$${equation.ToMarkdown(Output.Encoding)}$$");
                break;
            case CalloutBlock callout:
                WriteCallout(callout);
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

    private void WriteCallout(CalloutBlock callout)
    {
        StartBlock();
        var isNote = callout.Kind is CalloutKind.Note;
        switch (Callouts)
        {
            case CalloutForm.GitHub:
                Output.WriteLine(isNote ? "> [!NOTE]" : "> [!WARNING]");
                Output.WriteLine($"> {Text(callout.Text)}".TrimEnd());
                break;
            case CalloutForm.Quarto:
                // The text is one line, and a colon at its start has a backslash. So it cannot be the line that ends the callout.
                Output.WriteLine(isNote ? "::: {.callout-note}" : "::: {.callout-warning}");
                Output.WriteLine(Text(callout.Text));
                Output.WriteLine(":::");
                break;
            default:
                Output.WriteLine($"> {Text(RichText.Strong(callout.Kind + ":") + " " + callout.Text)}");
                break;
        }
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
            WriteRows(table);
        }

        WriteParagraphs(notes);
    }

    private void WriteRows(TableBlock table)
    {
        List<IEnumerable<RichText>> rows = [table.Columns.Select(column => column.Text), .. table.Rows];
        if (table.Omitted is { } omitted)
        {
            var text = RichText.Emphasis(TableNotes.Omitted(omitted, Options).ToString());
            rows.Insert(omitted.Index + 1, [text, .. Enumerable.Repeat(RichText.Empty, table.Columns.Length - 1)]);
        }

        // The dashes depend on every row and come before all but the headings.
        string[] lines = [.. rows.Select(row => Line(row.Select(cell => MarkdownText.Of(cell, Output.Encoding, MarkdownPlace.Cell))))];
        var dashes = ColumnDashes.Matter(lines)
            ? ColumnDashes.Count(rows.Select(row => row.Select(cell => MarkdownText.Visible(cell, Output.Encoding))), table.Columns.Length)
            : new int[table.Columns.Length];
        Output.WriteLine(lines[0]);
        Output.WriteLine(Line(table.Columns.Select((column, index) => Dashes(column.Alignment, dashes[index]))));
        foreach (var line in lines.AsSpan(1))
        {
            Output.WriteLine(line);
        }

        static string Line(IEnumerable<string> cells) => $"| {string.Join(" | ", cells)} |";

        // Pandoc counts the colon as a dash. GitHub asks for three dashes or more, although it reads fewer.
        static string Dashes(CellAlignment alignment, int count) =>
            alignment is CellAlignment.End ? new string('-', Math.Max(3, count - 1)) + ":" : new string('-', Math.Max(3, count));
    }

    private void WriteImage(ImageBlock image)
    {
        // The image can fail, so make and save all of it before the document gets any part of its block.
        var address = Images is { } folder
            ? LinkAddress.OfFile(
                folder.LinkPath,
                (_files ??= new(ImageDirectory ?? folder.Directory, pending: Files)).Save(image.Title, image.Source.MediaType is "image/png" ? ".png" : ".svg", image.Source.ToBytes()))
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
