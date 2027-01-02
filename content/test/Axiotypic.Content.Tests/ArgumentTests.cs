// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Content.Tests;

/// <summary>An error names the parameter that the caller wrote, in its own case. For a property, that is <c>value</c>.</summary>
public sealed class ArgumentTests
{
    private static readonly Uri s_refused = new("javascript:alert(1)");

    [Fact]
    public void AnErrorInAPageNamesTheTitleOrTheValue()
    {
        var page = new HtmlPage("a");
        Assert.Throws<ArgumentNullException>("Title", () => new HtmlPage(null!));
        Assert.Throws<ArgumentNullException>("value", () => page with { Title = null! });
        Assert.Throws<ArgumentNullException>("value", () => new HtmlPage("a") { Language = null! });
        Assert.Throws<ArgumentNullException>("value", () => page with { Language = null! });
        foreach (var empty in new[] { "", " \t" })
        {
            Assert.Throws<ArgumentException>("Title", () => new HtmlPage(empty));
            Assert.Throws<ArgumentException>("Title", () => new HtmlPage(Title: empty));
            Assert.Throws<ArgumentException>("value", () => new HtmlPage("a") { Title = empty });
            Assert.Throws<ArgumentException>("value", () => page with { Title = empty });
            Assert.Throws<ArgumentException>("value", () => new HtmlPage("a") { Language = empty });
            Assert.Throws<ArgumentException>("value", () => page with { Language = empty });
        }
    }

    [Fact]
    public void AnErrorInAnImageFolderNamesTheDirectoryTheLinkPathOrTheValue()
    {
        var folder = new ImageFolder("a", "");
        Assert.Throws<ArgumentNullException>("Directory", () => new ImageFolder(null!, "images"));
        Assert.Throws<ArgumentNullException>("LinkPath", () => new ImageFolder("a", null!));
        Assert.Throws<ArgumentNullException>("value", () => new ImageFolder("a", "") { Directory = null! });
        Assert.Throws<ArgumentNullException>("value", () => new ImageFolder("a", "") { LinkPath = null! });
        Assert.Throws<ArgumentNullException>("value", () => folder with { Directory = null! });
        Assert.Throws<ArgumentNullException>("value", () => folder with { LinkPath = null! });
        foreach (var empty in new[] { "", " \t" })
        {
            Assert.Throws<ArgumentException>("Directory", () => new ImageFolder(empty, "images"));
            Assert.Throws<ArgumentException>("Directory", () => new ImageFolder(LinkPath: "images", Directory: empty));
            Assert.Throws<ArgumentException>("value", () => new ImageFolder("a", "") { Directory = empty });
            Assert.Throws<ArgumentException>("value", () => folder with { Directory = empty });
        }

        // Without this check, the first image would fail, with the name of a parameter that the caller never wrote.
        const string NotAPath = "a\0b";
        Assert.Throws<ArgumentException>("Directory", () => new ImageFolder(NotAPath, ""));
        Assert.Throws<ArgumentException>("value", () => new ImageFolder("a", "") { Directory = NotAPath });
        Assert.Throws<ArgumentException>("value", () => folder with { Directory = NotAPath });
    }

    [Fact]
    public void AnErrorInARunNamesTheTextTheTargetOrTheValue()
    {
        var run = new TextRun("a");
        Assert.Throws<ArgumentNullException>("Text", () => new TextRun(null!));
        Assert.Throws<ArgumentNullException>("Text", () => new TextRun(Style: RunStyle.Code, Text: null!));
        Assert.Throws<ArgumentNullException>("value", () => new TextRun("a") { Text = null! });
        Assert.Throws<ArgumentNullException>("value", () => run with { Text = null! });
        foreach (var target in new[] { s_refused, new Uri("/relative", UriKind.Relative) })
        {
            Assert.Throws<ArgumentException>("Target", () => new TextRun("a", Target: target));
            Assert.Throws<ArgumentException>("value", () => new TextRun("a") { Target = target });
            Assert.Throws<ArgumentException>("value", () => run with { Target = target });
        }
    }

    [Fact]
    public void AnErrorInAMethodForTextNamesItsOwnParameter()
    {
        var address = new Uri("https://example.com");
        Assert.All<Func<string, RichText>>(
            [
                RichText.FromString, RichText.Strong, RichText.Emphasis, RichText.Code, text => RichText.Link(text, address), text => text,
                ContentOptions.Default.Text,
            ],
            make =>
            {
                Assert.Throws<ArgumentNullException>("text", () => make(null!));
                Assert.Empty(make("").Runs);
            });
        Assert.All<Func<RichText, RichText>>(
            [RichText.Strong, RichText.Emphasis, RichText.Code, text => RichText.Link(text, address)],
            make => Assert.Throws<ArgumentNullException>("text", () => make(null!)));
        Assert.All<Func<Uri, RichText>>(
            [target => RichText.Link("a", target), target => RichText.Link(RichText.Strong("a"), target), target => RichText.Link(RichText.Empty, target)],
            make =>
            {
                Assert.Throws<ArgumentNullException>("target", () => make(null!));
                Assert.Throws<ArgumentException>("target", () => make(s_refused));
            });
        Assert.Throws<ArgumentNullException>("left", () => (RichText)null! + "a");
        Assert.Throws<ArgumentNullException>("right", () => "a" + (RichText)null!);
        Assert.Throws<ArgumentNullException>("runs", () => RichText.FromRuns(null!));
    }

    [Fact]
    public void TheChecksOfARunAlsoApplyToOneWithAnEquation()
    {
        var run = RichText.Equation("x").Runs[0];
        Assert.Equal(-1, Assert.Throws<ArgumentOutOfRangeException>("value", () => run with { Style = (RunStyle)(-1) }).ActualValue);
        Assert.Throws<ArgumentNullException>("value", () => run with { Text = null! });
        Assert.Throws<ArgumentException>("value", () => run with { Target = s_refused });
    }

    [Fact]
    public void AnErrorInAPartOfAnInterpolatedStringNamesTheValue()
    {
        Assert.Throws<ArgumentNullException>("value", () => new RichText(0, 0).AppendLiteral(null!));
        Assert.Throws<ArgumentNullException>("value", () => new BlockTextHandler(0, 0).AppendLiteral(null!));
        Assert.Throws<ArgumentNullException>("value", () => new OptionsTextHandler(0, 0, ContentOptions.Default).AppendLiteral(null!));
        using var page = new TextContentWriter(TextWriter.Null);
        Assert.Throws<ArgumentNullException>("value", () => new ContentWriterHandler(0, 0, page).AppendLiteral(null!));
    }

    [Fact]
    public void AValueThatDoesNotFitInALineIsAnErrorInTheArgumentThatHoldsIt()
    {
        var table = new TableBlock([new("a")], []);
        FormattableString text = $"The data: {table}";
        using var page = new TextContentWriter(TextWriter.Null);

        Assert.Throws<ArgumentException>("value", () => ContentOptions.Default.Text($"The data: {table}"));
        Assert.Throws<ArgumentException>("value", () => page.Write($"The data: {table}"));
        Assert.Throws<ArgumentException>("value", () => page.WriteLine($"The data: {table}"));
        Assert.Throws<ArgumentException>("value", () => page.WriteHeading(1, $"The data: {table}"));
        Assert.Throws<ArgumentException>("text", () => ContentOptions.Default.Format(text));
        Assert.Throws<ArgumentException>("text", () => page.WriteFormat(text));
        Assert.Throws<ArgumentException>("text", () => page.WriteLineFormat(text));
        Assert.Throws<ArgumentException>("text", () => page.WriteHeadingFormat(1, text));
        Assert.Throws<ArgumentException>("value", () => ContentOptions.Default.GetContent(text));
        Assert.Throws<ArgumentException>("value", () => TextContentWriter.Render(text));
        Assert.Throws<ArgumentException>("value", () => page.Write(text));
        Assert.Throws<ArgumentException>("value", () => page.WriteLine(text));
        Assert.Throws<ArgumentException>("value", () => page.Write($"{text}"));
        Assert.Throws<ArgumentException>("text", () => page.WriteFormat($"{text}"));
        Assert.Throws<ArgumentException>("columns", () => TableBlock.Create(ContentOptions.Default, [1], new ContentColumn<int>("a", _ => table)));
        Assert.Throws<ArgumentException>("columns", () => page.WriteTable([1], new ContentColumn<int>("a", _ => table)));

        // A floating-point number takes another way through the options.
        var options = new ContentOptions { Formatters = ContentFormatters.Empty.With<double>((_, _) => RichContent.Create(table)) };
        Assert.Throws<ArgumentException>("columns", () => TableBlock.Create(options, [1.5], new ContentColumn<double>("a", value => value)));
    }

    [Fact]
    public void AnErrorInAnyOtherBlockOrColumnNamesTheParameter()
    {
        Assert.Throws<ArgumentOutOfRangeException>("level", () => new HeadingBlock(0, "a"));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => new HeadingBlock(7, $"a"));
        Assert.Throws<ArgumentNullException>("text", () => new HeadingBlock(1, (RichText)null!));
        Assert.Throws<ArgumentNullException>("text", () => new ParagraphBlock((RichText)null!));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => new ListBlock((ListKind)2));
        Assert.Throws<ArgumentNullException>("items", () => new ListBlock(ListKind.Bulleted, null!));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => new CalloutBlock((CalloutKind)(-1), $"a"));
        Assert.Throws<ArgumentNullException>("text", () => new CalloutBlock(CalloutKind.Note, (RichText)null!));
        Assert.Throws<ArgumentNullException>("text", () => new CodeBlock(null!));
        Assert.Throws<ArgumentException>("mediaType", () => new RawBlock("", "", RichContent.Empty));
        Assert.Throws<ArgumentNullException>("markup", () => new RawBlock("a", null!, RichContent.Empty));
        Assert.Throws<ArgumentNullException>("otherwise", () => new RawBlock("a", "", null!));
        var image = ImageSource.Png(_ => { });
        Assert.Throws<ArgumentNullException>("write", () => ImageSource.Svg(null!));
        Assert.Throws<ArgumentNullException>("write", () => ImageSource.Png(null!));
        Assert.Throws<ArgumentNullException>("output", () => image.WriteTo(null!));
        Assert.Throws<ArgumentException>("description", () => new ImageBlock(" ", image));
        Assert.Throws<ArgumentNullException>("source", () => new ImageBlock("a", null!));
        Assert.Throws<ArgumentNullException>("value", () => new ImageBlock("a", image) { Data = null! });
        Assert.Throws<ArgumentNullException>("heading", () => new ContentColumn<int>(null!, value => value));
        Assert.Throws<ArgumentNullException>("value", () => new ContentColumn<int>("a", null!));
        Assert.Throws<ArgumentNullException>("table", () => new TableBlock(null!));
        Assert.Throws<ArgumentOutOfRangeException>("Index", () => new OmittedRows(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("Count", () => new OmittedRows(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new OmittedRows(0, 1) with { Index = -1 });
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new OmittedRows(0, 1) with { Count = 0 });
        Assert.Throws<ArgumentNullException>("blocks", () => RichContent.Create(null!));
        Assert.Throws<ArgumentNullException>("content", () => RichContent.Empty.Add((RichContent)null!));
        Assert.Throws<ArgumentNullException>("format", () => ContentFormatters.Empty.With<int>(null!));
    }

    [Fact]
    public void ADirectoryThatIsNotAPathIsAnErrorInTheValue() =>
        Assert.Throws<ArgumentException>("value", () => new ConsoleContentWriter(TextWriter.Null) { FileDirectory = "a\0b" });

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(99)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void AStyleThatDoesNotExistIsRefused(int number)
    {
        var style = (RunStyle)number;
        var run = new TextRun("a", RunStyle.Strong);
        Assert.Equal(number, Assert.Throws<ArgumentOutOfRangeException>("Style", () => new TextRun("a", style)).ActualValue);
        Assert.Throws<ArgumentOutOfRangeException>("Style", () => new TextRun("", style));
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new TextRun("a") { Style = style });
        Assert.Equal(number, Assert.Throws<ArgumentOutOfRangeException>("value", () => run with { Style = style }).ActualValue);
        Assert.Throws<ArgumentOutOfRangeException>("Style", () => JsonSerializer.Deserialize<TextRun>($$"""{ "Text": "a", "Style": {{number}} }"""));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(99)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void AnAlignmentThatDoesNotExistIsRefused(int number)
    {
        var alignment = (CellAlignment)number;
        var heading = new TableHeading("a", CellAlignment.End);
        Assert.Equal(number, Assert.Throws<ArgumentOutOfRangeException>("Alignment", () => new TableHeading("a", alignment)).ActualValue);
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new TableHeading("a") { Alignment = alignment });
        Assert.Equal(number, Assert.Throws<ArgumentOutOfRangeException>("value", () => heading with { Alignment = alignment }).ActualValue);
        Assert.Equal(
            number,
            Assert.Throws<ArgumentOutOfRangeException>("value", () => new ContentColumn<int>("a", value => value) { Alignment = alignment }).ActualValue);
        Assert.Throws<ArgumentNullException>("Text", () => new TableHeading(null!));
        Assert.Throws<ArgumentNullException>("value", () => heading with { Text = null! });
    }

    [Fact]
    public void EachStyleKeepsItsLookInEveryFormat()
    {
        (RunStyle Style, string Markdown, string Html, string Terminal)[] looks =
        [
            (RunStyle.Plain, "a", "a", "a"),
            (RunStyle.Strong, "**a**", "<strong>a</strong>", "\e[1ma\e[22m"),
            (RunStyle.Emphasis, "*a*", "<em>a</em>", "\e[4ma\e[24m"),
            (RunStyle.Code, "`a`", "<code>a</code>", "a"),
        ];

        Assert.Equal(Enum.GetValues<RunStyle>(), looks.Select(look => look.Style));
        Assert.Equal(RunStyle.Plain, new TextRun("a").Style);
        foreach (var (style, markdown, html, terminal) in looks)
        {
            foreach (var run in new[] { new TextRun("a", style), new TextRun("a") { Style = style }, new TextRun("a", RunStyle.Code) with { Style = style } })
            {
                var text = RichText.FromRuns(run);
                Assert.Equal("a\n", TextContentWriter.Render(text));
                Assert.Equal(markdown + "\n", MarkdownContentWriter.Render(text));
                Assert.Equal($"<p>{html}</p>\n", HtmlContentWriter.Render(text));
                Assert.Equal(terminal + "\n", AtTerminal(text));
            }
        }
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(CellAlignment.Start, false)]
    [InlineData(CellAlignment.End, true)]
    public void EachAlignmentKeepsItsPlaceInEveryFormat(CellAlignment? alignment, bool isAtEnd)
    {
        var table = TableBlock.Create(ContentOptions.Default, [1], new ContentColumn<int>("abc", value => value) { Alignment = alignment });
        var chosen = isAtEnd ? CellAlignment.End : CellAlignment.Start;

        Assert.Equal(chosen, table.Columns[0].Alignment);
        foreach (var same in new[] { table, new TableBlock([new("abc", chosen)], [["1"]]), new TableBlock([new TableHeading("abc") with { Alignment = chosen }], [["1"]]) })
        {
            Assert.Equal(isAtEnd ? "abc\n---\n  1\n" : "abc\n---\n1\n", TextContentWriter.Render(same));
            Assert.Equal(isAtEnd ? "abc\n---\n  1\n" : "abc\n---\n1\n", AtTerminal(same));
            Assert.Equal($"| abc |\n| ---{(isAtEnd ? ":" : "")} |\n| 1 |\n", MarkdownContentWriter.Render(same));
            Assert.Contains(isAtEnd ? "<td style=\"text-align:end\">1</td>" : "<td>1</td>", HtmlContentWriter.Render(same), StringComparison.Ordinal);
        }

        Assert.Equal(CellAlignment.Start, new TableHeading("abc").Alignment);
    }

    /// <summary>A log can hold the text of a record, so its members stay in the order that the compiler gave them.</summary>
    [Fact]
    public void TheTextOfARunAndOfAHeadingKeepsTheOrderOfItsMembers()
    {
        Assert.StartsWith("TextRun { Style = Strong, Text = a, Equation = , Target = https://example.com/", new TextRun("a", RunStyle.Strong, new("https://example.com")).ToString(), StringComparison.Ordinal);
        Assert.Equal("TableHeading { Alignment = End, Text = a }", new TableHeading("a", CellAlignment.End).ToString());
    }

    private static string AtTerminal(object value)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output) { Terminal = new() { UsesEscapes = true, Width = 40 } })
        {
            page.Write(value);
        }

        return output.ToString();
    }
}
