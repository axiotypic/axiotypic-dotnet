// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using System.Linq;
using Axiotypic.Content;

// A report with a value that describes itself, a table and a formatter, as in content/Guide.md.
using var output = new StringWriter { NewLine = "\n" };
var options = new ContentOptions
{
    Formatters = ContentFormatters.Empty.With<Version>((version, inner) =>
        RichContent.Create(new ParagraphBlock(RichText.Strong(inner.Text($"version {version.Major}"))))),
};
using (var page = new TextContentWriter(output, options))
{
    page.WriteHeading(1, "Dose study");
    page.WriteLine($"The mean response is {12.345:F2} in {1200} rows, from {new Version(2, 1)}.");
    page.Write(new DoseSummary("Aspirin", 12.345, 10, 14.5));
    page.Write(TableBlock.Create(
        options,
        [("a", 0.1 + 0.2), ("b", 1234567.8)],
        new("Name", row => row.Item1),
        new("Value", row => row.Item2)));
}

const string Expected = """
    Dose study
    ==========

    The mean response is 12.35 in 1200 rows, from version 2.

    Aspirin
    -------

    Mean 12.35, 90% interval 10.00 to 14.50.

    Name    Value
    ----  -------
    a         0.3
    b     1234568

    Some numbers are rounded to 6 significant digits or to a whole number.

    """;
if (output.ToString() != Expected.ReplaceLineEndings("\n"))
{
    throw new InvalidOperationException($"The text is different:\n{output}");
}

try
{
    _ = RichText.Link("a", new Uri("javascript:alert(1)"));
    throw new InvalidOperationException("The link was accepted.");
}
catch (ArgumentException)
{
}

Console.Write(output);

// A page of each kind, with an image and a value that tries to add markup.
var directory = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;
try
{
    var figure = new ImageBlock("Points rise.", ImageSource.Svg(stream => stream.Write("<svg/>"u8))) { Title = "Dose" };
    using var markdown = new StringWriter { NewLine = "\n" };
    using (var page = new MarkdownContentWriter(markdown) { Images = new ImageFolder(directory, "images") })
    {
        page.WriteLine("1. <b> & www.example.com");
        page.Write(figure);
    }

    Check("1\\. \\<b> & www<!-- -->\\.example.com\n\n**Dose**\n\n![Points rise.](images/dose.svg)\n", markdown.ToString());
    Check("<svg/>", File.ReadAllText(Path.Combine(directory, "dose.svg")));

    using var html = new StringWriter { NewLine = "\n" };
    using (var page = new HtmlContentWriter(html) { Page = new HtmlPage("Dose study") })
    {
        page.WriteLine("<b>");
        page.Write(figure);
    }

    var body = html.ToString();
    Check(
        "<body>\n<p>&lt;b&gt;</p>\n<figure><img alt=\"Points rise.\" src=\"data:image/svg+xml;base64,PHN2Zy8+\"><figcaption>Dose</figcaption></figure>\n</body>\n</html>\n",
        body[body.IndexOf("<body>", StringComparison.Ordinal)..]);

    // A report that fails leaves the old file and image, and one that succeeds replaces both.
    var report = Path.Combine(directory, "report.md");
    var images = new ImageFolder(directory, "");
    File.WriteAllText(report, "old");
    try
    {
        MarkdownContentWriter.Save(
            report,
            page =>
            {
                page.Write(new ImageBlock("Points fall.", ImageSource.Svg(stream => stream.Write("<svg>new</svg>"u8))) { Title = "Dose" });
                throw new InvalidOperationException("The data is missing.");
            },
            images);
    }
    catch (InvalidOperationException error) when (error.Message == "The data is missing.")
    {
    }

    Check("old", File.ReadAllText(report));
    Check("<svg/>", File.ReadAllText(Path.Combine(directory, "dose.svg")));
    MarkdownContentWriter.Save(report, page => page.Write(figure), images);
    Check("**Dose**\n\n![Points rise.](dose.svg)\n", File.ReadAllText(report));
    HtmlContentWriter.Save(Path.Combine(directory, "report.html"), new HtmlPage("Dose study"), page => page.WriteLine("Points rise."));
    Check("dose.svg report.html report.md", string.Join(' ', Directory.GetFiles(directory).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)));
}
finally
{
    Directory.Delete(directory, recursive: true);
}

static void Check(string expected, string actual)
{
    if (expected != actual)
    {
        throw new InvalidOperationException($"The page is different:\n{actual}");
    }
}

// A browser has no terminal.
if (!OperatingSystem.IsBrowser())
{
    using var terminal = new StringWriter { NewLine = "\n" };
    using (var page = new ConsoleContentWriter(terminal) { Terminal = new() { Width = 12, UsesEscapes = true } })
    {
        page.WriteHeading(2, "Dose study");
        page.WriteLine($"The mean is {12.345:F2}.");
    }

    if (terminal.ToString() != "\e[1mDose study\e[22m\n\nThe mean is\n12.35.\n")
    {
        throw new InvalidOperationException($"The text for a terminal is different:\n{terminal}");
    }

    // The text is redirected, so a figure is saved only on request.
    using var saved = new StringWriter { NewLine = "\n" };
    var figures = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;
    try
    {
        var figure = new ImageBlock("Points rise.", ImageSource.Svg(stream => stream.Write("<svg/>"u8))) { Title = "Dose" };
        using (var page = new ConsoleContentWriter(saved) { FileDirectory = figures })
        {
            page.Write(figure);
        }

        using (var page = new ConsoleContentWriter(saved) { FileDirectory = figures, Files = SavedFiles.Always })
        {
            page.Write(figure);
        }

        var path = Path.Combine(figures, "dose.html");
        Check($"Dose\nPoints rise.\nDose\nPoints rise.\n{path}\n", saved.ToString());
        if (!File.ReadAllText(path).Contains("<h1>Dose</h1>", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The page of the figure has no title.");
        }
    }
    finally
    {
        Directory.Delete(figures, recursive: true);
    }

    // The checks compare what the program prints in and out of the browser, so this prints nothing.
    var settings = TerminalSettings.For(Console.Out);
    if (Console.IsOutputRedirected && (settings.Width is not null || settings.UsesEscapes))
    {
        throw new InvalidOperationException($"The redirected output has the settings of a terminal: {settings}");
    }
}

#if CHECK_BLOCK_NUMBER
// The text would depend on the culture of the machine.
_ = new ParagraphBlock($"Rows {1200}");
#endif

#if CHECK_TEXT_NUMBER
// So would each of these, which take RichText.
_ = new ListBlock(ListKind.Bulleted, $"Rows {1200}");
_ = RichText.Strong($"Mean {12.345:F2}");
#endif

#if CHECK_CHOSEN_TEXT
// C# makes the chosen text into a string first. WriteHeading would take it, without its style and in the culture of the machine.
using var strict = new TextContentWriter(TextWriter.Null);
strict.WriteHeadingFormat(1, args.Length is 0 ? $"The {RichText.Strong("mean")} is {12.345:F2}" : $"none");
#endif

internal sealed class DoseSummary(string drug, double mean, double lower, double upper) : IContentSource
{
    public RichContent ToContent(ContentOptions options) => RichContent.Create(
        new HeadingBlock(1, drug),
        new ParagraphBlock(options.Text($"Mean {mean:F2}, 90% interval {lower:F2} to {upper:F2}.")));
}
