// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text;

namespace Axiotypic.Content.Tests;

/// <summary>
/// One Markdown page with every block, for a person to look at on GitHub and in Quarto, and one page of callouts for each of them.
/// The test keeps the committed pages the same as what the writer gives. Render one with
/// <c>quarto render EveryBlock.md --to html</c>.
/// </summary>
public sealed class PageTests : IDisposable
{
    // Each has a meaning to GitHub or Quarto when nothing escapes it.
    private static readonly string[] s_values =
    [
        "<script>alert(1)</script> and <b>not bold</b>",
        "It costs $5 or $6, H~2~O is not x^2^, and ~~nothing is struck out~~",
        ":smile: is not a picture, and 12:30:45 is a time",
        "https://example.com/ and www.example.com are not links, and nor is name@example.com",
        "@name is not a person, #1 is not an issue, and [^1] is not a footnote",
        "{{< env HOME >}} is not the name of a directory",
        "\"Straight\" quotes, two dashes -- and three dots...",
        "[x] This is not a task",
        "iv) This is not the fourth item",
        "&copy; is not a sign, and \\alpha is not a letter",
        "An escape character (\u001B) and one that reverses text (\u202E) show as escapes",
    ];

    private static readonly string[] s_names =
    [
        "hours_slept", "cost in $", "50% & more", "#1 {a}", @"C:\new", "a^2 ~ b", "`code`", "a|b", "5*3*1", "x < y > z", "[a](b)", "@name", ":smile:", "www.example.com",
        "{{< env HOME >}}",
    ];

    private readonly string _directory = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void TheCommittedPagesAreWhatTheWriterGives()
    {
        if (Environment.GetEnvironmentVariable("AXIOTYPIC_UPDATE_SNAPSHOTS") == "1")
        {
            Write(SourceDirectory());
            return;
        }

        Write(_directory);
        var committed = Path.Combine(AppContext.BaseDirectory, "Pages");
        Assert.Equal(Files(committed), Files(_directory));
        Assert.All(Files(_directory), name => Assert.Equal(Text(committed, name), Text(_directory, name)));

        static string[] Files(string directory) =>
            [.. Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(directory, path)).Order(StringComparer.Ordinal)];
        static string Text(string directory, string name) => File.ReadAllText(Path.Combine(directory, name)).ReplaceLineEndings("\n");
    }

    private static void Write(string directory)
    {
        WriteEveryBlock(directory);
        WriteCallouts(directory, "GitHubCallouts.md", CalloutForm.GitHub);
        WriteCallouts(directory, "QuartoCallouts.md", CalloutForm.Quarto);
    }

    private static void WriteCallouts(string directory, string name, CalloutForm form) => MarkdownContentWriter.Save(
        Path.Combine(directory, name),
        page =>
        {
            page.WriteHeading(1, $"Callouts in the form of {form}");
            page.WriteBlock(new CalloutBlock(CalloutKind.Note, "This is a note, with " + RichText.Strong("strong") + " text."));
            page.WriteBlock(new CalloutBlock(CalloutKind.Warning, "This is a warning."));
            page.WriteBlock(new CalloutBlock(CalloutKind.Note, RichText.Equation(@"\beta_1") + " starts this note, and it ends with " + RichText.Equation(@"\beta_2")));
            page.WriteHeading(2, "Values that try to act as markup");
            page.WriteLine("Each value below is the text of one note.");
            foreach (var value in (string[])[":::", "::: {.callout-warning}", "[!WARNING]", "# This is not a title", .. s_values])
            {
                page.WriteBlock(new CalloutBlock(CalloutKind.Note, value));
            }
        },
        callouts: form);

    private static void WriteEveryBlock(string directory)
    {
        using var page = new MarkdownContentWriter(new StreamWriter(Path.Combine(directory, "EveryBlock.md")) { NewLine = "\n" })
        {
            CloseOutput = true,
            Images = new ImageFolder(Path.Combine(directory, "images"), "images"),
        };
        page.WriteHeading(1, "Every block in C#");
        page.WriteLine("This line ends here.");
        page.WriteLine($"This one is below it, with {RichText.Strong("strong")}, {RichText.Emphasis("stressed")} and {RichText.Code("code | text")} and {RichText.Link("a link", new Uri("https://example.com/a_(b)?c=1&d=2"))}.");
        page.WriteLine();
        page.WriteLine($"This is another paragraph. Part of a word can be str{RichText.Strong("(on)")}g.");

        page.WriteHeading(2, "Lists");
        page.WriteBlock(new ListBlock(ListKind.Bulleted, "A first list.", "It has two items."));
        page.WriteBlock(new ListBlock(ListKind.Bulleted, "A second list, with one item."));
        page.WriteBlock(new ListBlock(ListKind.Numbered, "Measure.", "Compare."));

        page.WriteHeading(2, "Tables");
        var table = TableBlock.Create(
            page.Options,
            [("Leeds", 12.3456789, "a|b"), ("東京", -9.5, @"\d+|\w"), ("Total", 1234567.8, "")],
            new("Site", row => row.Item1),
            new("Mean", row => row.Item2),
            new("Pattern", row => RichText.Code(row.Item3)));
        page.WriteBlock(new TableBlock(table)
        {
            Title = "The numbers are on the right",
            OmittedRows = new OmittedRows(2, 1000),
            Notes = ["Table: this is a note and not a caption."],
        });
        page.WriteBlock(new TableBlock([new("Empty")], []) { EmptyText = "This text stands in for a table with no rows." });

        page.WriteHeading(2, "Code");
        page.WriteBlock(new CodeBlock("if dose > 10:\n\tprint('high')\n\nprint(`x`)", "python"));
        page.WriteBlock(new CodeBlock("The next line is not the name of a directory:\n{{< env HOME >}}"));

        page.WriteHeading(2, $"Equations, such as {RichText.Equation("a < b")}");
        page.WriteBlock(new EquationBlock(
            @"\operatorname{logit}(\Pr(y_i = 1)) = \beta_0 + \sum_{k=1}^{K} \beta_k x_{ik}, \text{ where } \beta_k \sim \operatorname{Normal}(0, \sigma^2)"));
        page.WriteLine($"In a sentence, {RichText.Equation(@"\beta_k")} costs $5 or $6, and ({RichText.Equation(@"\frac{1}{n} \sum_{i=1}^{n} |x_i|")}) is between brackets.");
        page.WriteLine($"The sign before this equation is a dollar: ${RichText.Equation("x")}. These have nothing between them: 2{RichText.Equation("x")}3, {RichText.Equation("x")}{RichText.Equation("y")}, {RichText.Code("x")}{RichText.Equation("x")} and {RichText.Strong("x")}{RichText.Equation("x")}.");
        page.WriteBlock(new TableBlock([new("Name in a list"), new("Name in an equation")], s_names.Select(name => new RichText[] { name, RichText.Equation($@"\beta_{{{Equation.Text(name)}}}") })));

        page.WriteHeading(2, "Notes, images and markup");
        page.WriteBlock(new CalloutBlock(CalloutKind.Note, "This is a note."));
        page.WriteBlock(new CalloutBlock(CalloutKind.Warning, "This is a warning."));
        page.WriteBlock(new ImageBlock("The response rises with the dose.", Line("M5 45 95 5")) { Title = "Response by dose" });
        page.WriteBlock(new ImageBlock("The response falls with the dose.", Line("M5 5 95 45")) { Title = "Response by dose" });
        page.WriteBlock(new RawBlock("text/markdown", "This markup is *not* escaped.", RichContent.Empty));
        page.WriteBlock(new RawBlock("text/html", "<hr>", RichContent.Create(new ParagraphBlock("This text stands in for markup in HTML."))));

        page.WriteHeading(2, "Values that try to act as markup");
        page.WriteLine("Each value below shows as plain text, first in a list and then in a table.");
        page.WriteBlock(new ListBlock(ListKind.Bulleted, [.. s_values.Select(value => (RichText)value)]));
        page.WriteBlock(new TableBlock([new("Text"), new("Code")], s_values.Select(value => new RichText[] { value, RichText.Code(value) })));
    }

    private static ImageSource Line(string path) => ImageSource.Svg(output => output.Write(Encoding.UTF8.GetBytes(
        $"""<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100" viewBox="0 0 100 50"><rect width="100" height="50" fill="white"/><path d="{path}" stroke="black"/></svg>""" + "\n")));

    // Recording writes to the source tree, so it works only in a local build. A CI build maps this path to /_/.
    private static string SourceDirectory([CallerFilePath] string path = "") =>
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path)!, "Pages")).FullName;
}
