// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>Writes HTML: part of a page, or a complete page.</summary>
/// <remarks>
/// <para>
/// <b>Text</b> shows as it is. The writer encodes all of it, so a value cannot add an element or end an attribute. A character that
/// could act on a terminal, or that reverses the direction of the text, shows as an escape such as <c>\u001B</c>. A browser shows
/// several spaces in a row as one.
/// </para>
/// <para>
/// <b>Equations</b> become MathML, which current browsers show without a script.
/// </para>
/// <para>
/// <b>Images</b> are inside the page. Each has its own <c>img</c> element, so two figures can use the same names, and a script in an
/// image does not run.
/// </para>
/// <para>
/// <b>Part of a page</b> has no stylesheet, so the table cells carry their own alignment. Your stylesheet can use the classes
/// <c>content-note</c>, <c>content-warning</c>, <c>content-table-notes</c> and <c>content-equation</c>.
/// </para>
/// <para>
/// <b>Markup.</b> A <see cref="RawBlock"/> of the type <c>text/html</c> is written without escaping. Use only trusted markup.
/// A complete page has a content security policy that blocks scripts and external images. Links can still lead to other pages.
/// </para>
/// </remarks>
public sealed class HtmlContentWriter : ContentWriter
{
    // The styles of the page include the style attribute of a cell, which only 'unsafe-inline' allows. The last two directives do
    // not follow default-src. See https://developer.mozilla.org/docs/Web/HTTP/Guides/CSP.
    private const string Policy =
        "default-src 'none'; img-src data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'";

    private const string Styles = """
        body { margin: 2rem auto; max-width: 60rem; padding: 0 1rem; font-family: system-ui, sans-serif; line-height: 1.5; }
        table { border-collapse: collapse; margin: 1rem 0; }
        caption { font-weight: bold; text-align: start; }
        th, td { border-bottom: 1px solid #ccc; padding: 0.25rem 0.75rem; vertical-align: top; }
        pre { background: #f5f5f5; overflow-x: auto; padding: 0.75rem; }
        figure { margin: 1rem 0; }
        img { height: auto; max-width: 100%; }
        .content-note, .content-warning { border-inline-start: 4px solid #0969da; padding-inline-start: 0.75rem; }
        .content-warning { border-color: #bf5b00; }
        .content-table-notes { font-size: 0.9em; }
        .content-equation { overflow-x: auto; overflow-y: hidden; }
        """;

    private bool _hasStarted;

    /// <param name="output">
    /// Gets the HTML. Its <see cref="TextWriter.NewLine"/> ends each line. A complete page says that it is in UTF-8, which is the
    /// default of a <see cref="StreamWriter"/>.
    /// </param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    public HtmlContentWriter(TextWriter output, ContentOptions? options = null)
        : base(output, options)
    {
    }

    /// <summary>What a complete page needs, or <see langword="null"/> to write part of a page.</summary>
    public HtmlPage? Page { get; init; }

    /// <summary>
    /// Saves a page to a file. The file takes the place of any old one only after <paramref name="write"/> returns. If something
    /// fails before then, the old file stays as it was.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="page">What a complete page needs, or <see langword="null"/> to save part of a page.</param>
    /// <param name="write">Writes the content of the page. The writer is of no use after it returns.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <remarks>
    /// <para>
    /// The file is in UTF-8, and each line ends with <c>\n</c> on every system. On Linux and macOS it keeps the permissions of the
    /// old one.
    /// </para>
    /// <para>
    /// <b>No async lambda.</b> The document is complete when <paramref name="write"/> returns. C# accepts an <c>async</c> lambda here,
    /// but it returns at its first <c>await</c> that has to wait. The file then has only what came before, and an error after it can
    /// end the program. Get the data before you call this method, or use <see cref="SaveAsync"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="IOException">The directory does not exist, or the file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or the file cannot be replaced.</exception>
    public static void Save(string path, HtmlPage? page, Action<HtmlContentWriter> write, ContentOptions? options = null) =>
        SavedDocument.Save(path, write, (output, _) => new HtmlContentWriter(output, options) { Page = page });

    /// <summary>
    /// Saves a page to a file with a function that can wait for its data. The file takes the place of any old one only after the
    /// task from <paramref name="write"/> has completed. If something fails before then, the old file stays as it was.
    /// </summary>
    /// <param name="path">The file, in a directory that exists.</param>
    /// <param name="page">What a complete page needs, or <see langword="null"/> to save part of a page.</param>
    /// <param name="write">Writes the content of the page. The writer is of no use after the task completes.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <param name="cancellationToken">
    /// Goes to <paramref name="write"/>. If it is canceled before the file takes its place, the old file stays.
    /// </param>
    /// <returns>A task that completes when the new file is in its place.</returns>
    /// <remarks>
    /// <para>
    /// The file is in UTF-8, and each line ends with <c>\n</c> on every system. On Linux and macOS it keeps the permissions of the
    /// old one.
    /// </para>
    /// <para>
    /// This method awaits the task before it ends the document, so C# and F# can both wait for data in the middle of one. After an
    /// error, the task has the exception that <paramref name="write"/> threw.
    /// </para>
    /// <para>
    /// Only an <c>await</c> in your function frees the thread. Each call to the writer does all of its work before it returns, and
    /// this method blocks a thread while it ends the document and moves the file to its place. Let one call to the writer end before
    /// you make the next.
    /// </para>
    /// <para>
    /// A cancellation does not interrupt <paramref name="write"/>. The function gets the token and passes it to what it awaits. If
    /// it ignores the token, this method still waits for it, and then discards the document. Once the file starts to take its
    /// place, a cancellation has no effect.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    /// <exception cref="IOException">The directory does not exist, or the file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is that of a directory, or the file cannot be replaced.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. The old file stays as it was.</exception>
    public static Task SaveAsync(
        string path,
        HtmlPage? page,
        Func<HtmlContentWriter, CancellationToken, Task> write,
        ContentOptions? options = null,
        CancellationToken cancellationToken = default) =>
        SavedDocument.SaveAsync(path, write, (output, _) => new HtmlContentWriter(output, options) { Page = page }, cancellationToken);

    /// <summary>Writes one value as part of a page.</summary>
    /// <param name="value">The value. A <see langword="null"/> gives no text.</param>
    /// <param name="options">The culture and the limits, or <see langword="null"/> for the default.</param>
    /// <returns>The HTML. Each line ends with <c>\n</c> on every system.</returns>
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
        using (var writer = new HtmlContentWriter(output, options))
        {
            writer.Write(value);
        }

        return output.ToString();
    }

    /// <inheritdoc/>
    protected override void WriteCore(Block block)
    {
        // An image can fail, so make all of it before the page gets any part of its block.
        var image = block is ImageBlock { Source: var source } ? source.ToBytes() : [];
        Start();
        switch (block)
        {
            case HeadingBlock heading:
                Output.WriteLine($"<h{heading.Level}>{Text(heading.Text)}</h{heading.Level}>");
                break;
            case ParagraphBlock paragraph:
                WriteParagraphs(paragraph.Lines);
                break;
            case ListBlock list:
                WriteList(list);
                break;
            case CodeBlock code:
                WriteCode(code);
                break;
            case EquationBlock { Equation: var equation }:
                Output.WriteLine($"<p class=\"content-equation\">{equation.ToHtml(Output.Encoding, isBlock: true)}</p>");
                break;
            case CalloutBlock callout:
                Output.WriteLine($"<p class=\"content-{(callout.Kind is CalloutKind.Warning ? "warning" : "note")}\"><strong>{callout.Kind}:</strong> {Text(callout.Text)}</p>");
                break;
            case TableBlock table:
                WriteTable(table);
                break;
            case ImageBlock figure:
                WriteImage(figure, image);
                break;
            case RawBlock raw:
                WriteRaw(raw);
                break;
        }
    }

    /// <summary>Ends a complete page.</summary>
    protected override void WriteEnd()
    {
        Start();
        if (Page is not null)
        {
            Output.WriteLine("</body>");
            Output.WriteLine("</html>");
        }
    }

    private void Start()
    {
        if (_hasStarted)
        {
            return;
        }

        _hasStarted = true;
        if (Page is not { } page)
        {
            return;
        }

        Output.WriteLine("<!DOCTYPE html>");
        Output.WriteLine($"<html lang=\"{Encode(page.Language)}\">");
        Output.WriteLine("<head>");
        Output.WriteLine("<meta charset=\"utf-8\">");
        Output.WriteLine($"<meta http-equiv=\"Content-Security-Policy\" content=\"{Policy}\">");
        Output.WriteLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        Output.WriteLine($"<title>{Encode(page.Title)}</title>");
        Output.WriteLine("<style>");
        foreach (var line in LineBreaks.Split(Styles))
        {
            Output.WriteLine(line);
        }

        Output.WriteLine("</style>");
        Output.WriteLine("</head>");
        Output.WriteLine("<body>");
    }

    private string Encode(string text) => HtmlText.Line(text, Output.Encoding);

    private string Text(RichText text)
    {
        if (text.Runs is [{ Style: RunStyle.Plain, Target: null, Equation: null } plain])
        {
            return HtmlText.Line(plain, Output.Encoding);
        }

        var written = new StringBuilder();
        foreach (var run in text.Runs)
        {
            if (run.Target is { } target)
            {
                _ = written.Append("<a href=\"").Append(Encode(LinkAddress.Of(target))).Append("\">");
            }

            var tag = run.Style switch
            {
                _ when run.Equation is not null => null,
                RunStyle.Strong => "strong",
                RunStyle.Emphasis => "em",
                RunStyle.Code => "code",
                _ => null,
            };
            var value = run.Equation?.ToHtml(Output.Encoding, isBlock: false) ?? HtmlText.Line(run, Output.Encoding);
            _ = tag is null ? written.Append(value) : written.Append(CultureInfo.InvariantCulture, $"<{tag}>{value}</{tag}>");
            if (run.Target is not null)
            {
                _ = written.Append("</a>");
            }
        }

        return written.ToString();
    }

    /// <summary>Writes lines with a break between them. As in Markdown, an empty line starts another paragraph.</summary>
    private void WriteParagraphs(IEnumerable<RichText> lines, string start = "<p>")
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
                Output.WriteLine("<br>");
            }

            Output.Write((isOpen ? "" : start) + Text(line));
            isOpen = true;
        }

        End();

        void End()
        {
            if (isOpen)
            {
                Output.WriteLine("</p>");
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

        var tag = list.Kind is ListKind.Numbered ? "ol" : "ul";
        Output.WriteLine($"<{tag}>");
        foreach (var item in list.Items)
        {
            Output.WriteLine($"<li>{Text(item)}</li>");
        }

        Output.WriteLine($"</{tag}>");
    }

    private void WriteCode(CodeBlock code)
    {
        // The encoding of the output does not matter to the first call, because the second one writes a reference where it does.
        var text = HtmlText.Encode(DisplayText.Message(Encoding.UTF8, code.Text), Output.Encoding);
        Output.Write(CodeText.Language(code) is { } language ? $"<pre><code class=\"language-{language}\">" : "<pre><code>");
        Output.Write(string.Join(Output.NewLine, CodeText.Lines(text)));
        Output.WriteLine("</code></pre>");
    }

    private void WriteTable(TableBlock whole)
    {
        var (table, notes) = TableLimit.Apply(whole, Options);
        if (table.Rows.IsEmpty && table.Omitted is null && table.EmptyText is { } empty)
        {
            WriteParagraphs(table.Title is { } name ? [RichText.Strong(name), empty] : [empty]);
        }
        else
        {
            Output.WriteLine("<table>");
            if (table.Title is { } title)
            {
                Output.WriteLine($"<caption>{Text(title)}</caption>");
            }

            Output.WriteLine("<thead>");
            WriteRow(table, table.Columns.Select(column => column.Text), "th scope=\"col\"", "th");
            Output.WriteLine("</thead>");
            Output.WriteLine("<tbody>");
            for (var row = 0; row <= table.Rows.Length; row++)
            {
                if (table.Omitted is { } omitted && omitted.Index == row)
                {
                    Output.WriteLine($"<tr><td colspan=\"{table.Columns.Length.ToString(CultureInfo.InvariantCulture)}\"><em>{Text(TableNotes.Omitted(omitted, Options))}</em></td></tr>");
                }

                if (row < table.Rows.Length)
                {
                    WriteRow(table, table.Rows[row], "td", "td");
                }
            }

            Output.WriteLine("</tbody>");
            Output.WriteLine("</table>");
        }

        WriteParagraphs(notes, "<p class=\"content-table-notes\">");
    }

    private void WriteRow(TableBlock table, IEnumerable<RichText> cells, string start, string end)
    {
        Output.Write("<tr>");
        foreach (var (cell, column) in cells.Zip(table.Columns))
        {
            // Without a style, a browser puts a heading in the middle of its cell and everything else at the start.
            var style = column.Alignment is CellAlignment.End ? " style=\"text-align:end\"" : end is "th" ? " style=\"text-align:start\"" : "";
            Output.Write($"<{start}{style}>{Text(cell)}</{end}>");
        }

        Output.WriteLine("</tr>");
    }

    private void WriteImage(ImageBlock image, ReadOnlySpan<byte> bytes)
    {
        var title = image.Title is { Length: > 0 } text ? $"<figcaption>{Encode(text)}</figcaption>" : "";
        Output.Write($"<figure><img alt=\"{Encode(image.Description)}\" src=\"data:{image.Source.MediaType};base64,");
        Output.Write(Convert.ToBase64String(bytes));
        Output.WriteLine($"\">{title}</figure>");
    }

    private void WriteRaw(RawBlock raw)
    {
        if (!raw.IsOfType("text/html"))
        {
            foreach (var other in raw.Alternatives("text/html"))
            {
                WriteCore(other);
            }
        }
        else if (raw.Markup.Length > 0)
        {
            foreach (var line in CodeText.Lines(raw.Markup))
            {
                Output.WriteLine(line);
            }
        }
    }
}
