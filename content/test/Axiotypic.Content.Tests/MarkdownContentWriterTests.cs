// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using Markdig.Extensions.Alerts;
using Markdig.Extensions.CustomContainers;
using Markdig.Extensions.Tables;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Content.Tests;

/// <summary>Each block as Markdown, read back with Markdig.</summary>
public sealed partial class MarkdownContentWriterTests
{
    private static readonly ImageSource s_svg = ImageSource.Svg(output => output.Write("<svg/>"u8));

    [Fact]
    public void EachBlockHasAMarkdownForm()
    {
        var content = RichContent.Create(
            new HeadingBlock(1, "Dose #"),
            new HeadingBlock(6, ""),
            new ParagraphBlock("A " + RichText.Strong("b") + ", " + RichText.Emphasis("c") + ", " + RichText.Code("d_e") + " " + RichText.Link("f", new Uri("https://example.com/a_(b)?c=1&d=2"))),
            new ParagraphBlock(["one", "two", "", "", "three"]),
            new ListBlock(ListKind.Bulleted, "one", "", "two"),
            new ListBlock(ListKind.Bulleted, "other"),
            new ListBlock(ListKind.Numbered, "one", "two"),
            new ListBlock(ListKind.Numbered),
            new CodeBlock("if a:\n\tb\r\n\n    c\n", "python"),
            new CodeBlock("```", "{r}"),
            new CalloutBlock(CalloutKind.Note, "Read this."),
            new CalloutBlock(CalloutKind.Warning, "Stop."),
            new ImageBlock("Points rise.", ImageSource.Svg(_ => throw new InvalidOperationException("No image is needed."))) { Title = "Dose" },
            new RawBlock("Text/Markdown; charset=utf-8", "<!-- a -->\n\n| x |\n", RichContent.Create(new ParagraphBlock("other"))),
            new RawBlock("text/html", "<b>", RichContent.Create(new ParagraphBlock("other"), new ParagraphBlock("more"))),
            new RawBlock("text/markdown", "", RichContent.Create(new ParagraphBlock("other"))));

        Assert.Equal(
            """
            # Dose \#

            ######

            A **b**, *c*, `d_e` [f](https://example.com/a\_\(b\)?c=1&d=2)

            one\
            two

            three

            - one
            -
            - two

            <!-- -->

            - other

            1. one
            2. two

            ```python
            if a:
            	b

                c
            ```

            ````
            ```
            ````

            > **Note:** Read this.

            > **Warning:** Stop.

            **Dose**

            Points rise.

            <!-- a -->

            | x |

            other

            more

            """.ReplaceLineEndings("\n"),
            MarkdownContentWriter.Render(content));
    }

    [Fact]
    public void ATableHasItsTitleNotesAndTheRowsThatItLeavesOut()
    {
        var table = new TableBlock([new("Name"), new("n", CellAlignment.End)], [["a|b", "-1.5"], [RichText.Code("c|d"), "2"]])
        {
            Title = "Doses: " + RichText.Code("x"),
            OmittedRows = new OmittedRows(1, 1000),
            Notes = ["A note.", "Table: another."],
            RoundedDigits = 6,
        };

        Assert.Equal(
            """
            <strong>Doses: </strong>`x`

            | Name | n |
            | --- | ---: |
            | a\|b | -1.5 |
            | *(1,000 rows not shown)* |  |
            | <code>c\|d</code> | 2 |

            A note.\
            Table\: another.\
            Some numbers are rounded to 6 significant digits or to a whole number.

            """.ReplaceLineEndings("\n"),
            MarkdownContentWriter.Render(table));
        Assert.Equal("Nothing.\n", MarkdownContentWriter.Render(new TableBlock([new("a")], []) { EmptyText = "Nothing." }));
        Assert.Equal("| a |\n| --- |\n", MarkdownContentWriter.Render(new TableBlock([new("a")], [])));
    }

    [Theory]
    [InlineData(CalloutForm.Quotation, "> **Note:** Read *this*.\n\n> **Warning:** Stop.\n")]
    [InlineData(CalloutForm.GitHub, "> [!NOTE]\n> Read *this*.\n\n> [!WARNING]\n> Stop.\n")]
    [InlineData(CalloutForm.Quarto, "::: {.callout-note}\nRead *this*.\n:::\n\n::: {.callout-warning}\nStop.\n:::\n")]
    public void ACalloutHasTheFormThatTheWriterIsSetTo(CalloutForm form, string expected)
    {
        var note = new CalloutBlock(CalloutKind.Note, "Read " + RichText.Emphasis("this") + ".");
        var warning = new CalloutBlock(CalloutKind.Warning, "Stop.");

        // A block on its own takes another way through the writer than one in the content of a value.
        Assert.Equal(expected, Written(form, page =>
        {
            page.WriteBlock(note);
            page.WriteBlock(warning);
        }));
        Assert.Equal(expected, Written(form, page => page.Write(RichContent.Create(note, warning))));
    }

    [Fact]
    public void AFormThatDoesNotExistIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new MarkdownContentWriter(TextWriter.Null) { Callouts = (CalloutForm)3 });

    // Pandoc 3.10, which is in Quarto 1.11.10, gives these shares: 11.3, 12.9 and 75.8%. Before, each column had a third.
    [Fact]
    public void AColumnOfLongTextGetsAWiderShareThanAShortOne()
    {
        const string Reason =
            "The estimate depends on one site that enrolled most of the patients, and its interval includes no effect at all. "
            + "Repeat the analysis without that site before you report the result.";
        var table = new TableBlock([new("Check"), new("Result"), new("Reason")], [["A1", "Passed", Reason], ["A2", "Failed", "Too few rows."]]);

        Assert.Equal([11.3, 12.9, 75.8], MarkdownReader.Shares(MarkdownContentWriter.Render(table)).Select(share => Math.Round(share, 1)));
    }

    // Pandoc ignores the dashes up to 72 characters. It counts the source, so an escape or the address of a link counts too.
    [Fact]
    public void OnlyATableWithALineLongerThan72CharactersGetsMoreDashes()
    {
        // The pipes and the spaces take 7 characters, and the first cell takes 4. A column has two dashes more than its text needs.
        Assert.Equal("| --- | ---: |", Dashes(new string('b', 61)));
        Assert.Equal($"| ------ | {new string('-', 63)}: |", Dashes(new string('b', 62)));
        Assert.Equal("| --- | ---: |", Dashes(new string('*', 30) + "b"));
        Assert.NotEqual("| --- | ---: |", Dashes(new string('*', 31)));
        Assert.Equal("| ------ | -----: |", Dashes(RichText.Link("data", new Uri("https://example.com/" + new string('p', 60)))));
        Assert.Equal("| --- | ---: |", Dashes(string.Concat(Enumerable.Repeat("東", 30)) + "b"));
        Assert.NotEqual("| --- | ---: |", Dashes(string.Concat(Enumerable.Repeat("東", 31))));

        static string Dashes(RichText text) =>
            MarkdownContentWriter.Render(new TableBlock([new("Name"), new("n", CellAlignment.End)], [["abcd", text]])).Split('\n')[1];
    }

    [Fact]
    public void AColumnHasRoomForItsLongestWordIfTheWordsFitOnALine()
    {
        const string Name = "TransformationStatus";
        var text = string.Concat(Enumerable.Repeat("Several short words. ", 100)).TrimEnd();
        string[] dashes = Dashes([new("Variable"), new("Estimate", CellAlignment.End), new("Note")], [Name, "-1234.567", text]);

        Assert.True(dashes[0].Length > Name.Length);
        Assert.True(dashes[1].Length > "-1234.567".Length);
        Assert.Equal(72 - dashes[0].Length - dashes[1].Length, dashes[2].Length);

        // A line of a page cannot hold this word. The other columns keep theirs.
        dashes = Dashes([new("Name"), new("Hash"), new("Note")], ["report", RichText.Code(new string('a', 500)), "Unchanged since May."]);
        Assert.True(dashes[0].Length > "report".Length);
        Assert.True(dashes[2].Length > "Unchanged".Length);
        Assert.InRange(dashes[1].Length, 40, 72);

        // Japanese has no spaces, and a line can break between two of its characters.
        dashes = Dashes([new("Id"), new("Text"), new("Note")], ["1", string.Concat(Enumerable.Repeat("東京", 100)), "Several " + Name]);
        Assert.True(dashes[2].Length > Name.Length);

        // With this many columns nothing fits, so the shares follow the words.
        dashes = Dashes(Enumerable.Range(1, 30).Select(_ => new TableHeading("ab")), [.. Enumerable.Repeat<RichText>("ab", 29), "abcdefgh"]);
        Assert.Equal([.. Enumerable.Repeat("----", 29), "----------"], dashes);

        static string[] Dashes(IEnumerable<TableHeading> headings, RichText[] row) =>
            MarkdownContentWriter.Render(new TableBlock(headings, [row])).Split('\n')[1].Trim('|', ' ').Split(" | ");
    }

    // The line for the rows that are left out is in the first column too.
    [Fact]
    public void TheRowsThatAreLeftOutKeepTheirPlaceInATableWithLongText()
    {
        var text = string.Concat(Enumerable.Repeat("word ", 20)).TrimEnd();
        var table = new TableBlock([new("n", CellAlignment.End), new("Text")], [["1", text], ["9", "b"]]) { OmittedRows = new OmittedRows(1, 7) };
        var lines = MarkdownContentWriter.Render(table).Split('\n');

        Assert.Equal(["| n | Text |", $"| 1 | {text} |", "| *(7 rows not shown)* |  |", "| 9 | b |", ""], [lines[0], .. lines[2..]]);
        Assert.Matches(@"^\| -{7,}: \| -{50,} \|$", lines[1]);
    }

    // Ordinary text must stay easy to read in the source.
    [Theory]
    [InlineData("Mean 12.35, 90% interval -10.00 to +14.50 (n = 5).")]
    [InlineData("It isn't certain: 12:30:45, a/b, R&D, C# and snake_case_name!")]
    [InlineData("-5.2")]
    [InlineData("a < b, a <5 and c > d; x=1, #1 of 3 + 2 - 1")]
    public void OrdinaryTextIsNotEscaped(string text) => Assert.Equal(text + "\n", MarkdownContentWriter.Render(text));

    [Theory]
    [InlineData("1. a", @"1\. a")]
    [InlineData("(iv) a", @"(iv\) a")]
    [InlineData("- a", @"\- a")]
    [InlineData("# a", @"\# a")]
    [InlineData(" a ", "&#32;a&#32;")]
    [InlineData("a--b...", @"a\-\-b\...")]
    [InlineData("https://a.example", @"https\:<!-- -->//a.example")]
    [InlineData("www.a.example", @"www<!-- -->\.a.example")]
    [InlineData(":smile: 12:30:45", @"\:<span></span>smile: 12:30:45")]
    [InlineData("a@b.example", @"a\@<!-- -->b.example")]
    [InlineData("&lt;", @"\&lt;")]
    [InlineData("<b>", @"\<b>")]
    [InlineData("{{< env HOME >}}", @"\{\{< env HOME >}}")]
    [InlineData("a\u001B\n\u202E", @"a\\u001B", "\\\n", @"\\u202E")]
    public void TextWithAMeaningIsEscaped(string text, params string[] expected) =>
        Assert.Equal(string.Concat(expected) + "\n", MarkdownContentWriter.Render(text));

    [Fact]
    public void AMarkBesideALetterBecomesATagWhereItWouldHaveNoEffect()
    {
        Assert.Equal("a**b**c\n", Written("a" + RichText.Strong("b") + "c"));
        Assert.Equal("a<strong>(b)</strong>c\n", Written("a" + RichText.Strong("(b)") + "c"));
        Assert.Equal("a **(b)** c\n", Written("a " + RichText.Strong("(b)") + " c"));
        Assert.Equal("<strong>a</strong><em>b</em>\n", Written(RichText.Strong("a") + RichText.Emphasis("b")));
        Assert.Equal("Wow\\![a](https://a.example/)\n", Written("Wow!" + RichText.Link("a", new Uri("https://a.example"))));
        Assert.Equal("<code>a\\`b</code> <code> c</code>\n", Written(RichText.Code("a`b") + " " + RichText.Code(" c")));

        static string Written(RichText text) => MarkdownContentWriter.Render(text);
    }

    [Fact]
    public void AnEncodingThatDropsARunJoinsTheCodeOnEitherSide()
    {
        var mark = RichText.FromRuns(TextRun.Formatted("\u200E"));
        using var bytes = new MemoryStream();
        using (var writer = new MarkdownContentWriter(new StreamWriter(bytes, Encoding.ASCII) { NewLine = "\n" }) { CloseOutput = true })
        {
            writer.WriteLine(RichText.Code("left") + mark + RichText.Code("right"));
            writer.WriteLine(mark + RichText.Strong("end"));
        }

        Assert.Equal("`leftright`\\\n**end**\n", Encoding.ASCII.GetString(bytes.ToArray()));
    }

    // Pandoc does both of these after it has removed the backslashes, and Markdig does neither.
    [Fact]
    public void PandocFindsNoTaskAndNoEndOfAHeading()
    {
        Assert.Equal(
            """
            # C\#\#

            - \[<!-- -->x\] a
            - \[<!-- --> \]
            - \[y\] a

            """.ReplaceLineEndings("\n"),
            MarkdownContentWriter.Render(RichContent.Create(
            new HeadingBlock(1, "C##"),
            new ListBlock(ListKind.Bulleted, "[x] a", "[ ]", "[y] a"))));
    }

    // Quarto puts the value of the variable in the page, even inside code.
    [Fact]
    public void AShortcodeOfQuartoDoesNotReachItAnywhere()
    {
        const string Code = "{{< env HOME >}}";
        var content = RichContent.Create(
            new HeadingBlock(1, Code),
            new ParagraphBlock(RichText.Code(Code)),
            new CodeBlock($"a\n\n{Code}\n<b>", "python"),
            new ImageBlock(Code, s_svg) { Title = Code },
            new TableBlock([new(RichText.Code(Code))], [[RichText.Strong(Code)]]));
        var markdown = MarkdownContentWriter.Render(content);

        Assert.DoesNotContain("{{<", markdown, StringComparison.Ordinal);
        Assert.Contains("<pre><code>a\n\n{{&lt; env HOME &gt;}}\n&lt;b&gt;</code></pre>\n", markdown, StringComparison.Ordinal);
    }

    [Trait("Tier", "Slow")]
    [Fact]
    public void RandomTextComesBackUnchangedAndChangesNothingAroundIt()
    {
        const int Seed = 900;
        var random = new Random(Seed);

        // Each round writes 10 strings or more.
        for (var round = 0; round < 20_000; round++)
        {
            RichText[] texts =
            [
                .. Enumerable.Range(0, 5).Select(_ => (RichText)HostileText.Next(random)),
                .. Enumerable.Range(0, 5).Select(_ => HostileText.NextStyled(random)),
            ];
            random.Shuffle(texts);
            var code = HostileText.Next(random) + "\n" + HostileText.Next(random);
            var markdown = MarkdownContentWriter.Render(RichContent.Create(
                new HeadingBlock(2, texts[0]),
                new ParagraphBlock([texts[1], texts[2], texts[3]]),
                new ListBlock(ListKind.Bulleted, texts[4], texts[5]),
                new ListBlock(ListKind.Bulleted, texts[6]),
                new CodeBlock(code, HostileText.Next(random)),
                new CalloutBlock(CalloutKind.Note, texts[7]),
                new ListBlock(ListKind.Numbered, texts[8]),
                new ParagraphBlock(texts[9])));

            try
            {
                var blocks = MarkdownReader.Blocks(markdown);
                Assert.Equal(8, blocks.Count);
                AssertText(texts[0], MarkdownReader.Text(Assert.IsType<Markdig.Syntax.HeadingBlock>(blocks[0])));
                AssertLines(texts[1..4], blocks[1]);
                var list = Assert.IsType<Markdig.Syntax.ListBlock>(blocks[2]);
                Assert.Equal(2, list.Count);
                AssertText(texts[4], MarkdownReader.OnlyText((ListItemBlock)list[0]));
                AssertText(texts[5], MarkdownReader.OnlyText((ListItemBlock)list[1]));
                AssertText(texts[6], MarkdownReader.OnlyText((ListItemBlock)Assert.Single(Assert.IsType<Markdig.Syntax.ListBlock>(blocks[3]))));
                AssertCode(code, blocks[4]);
                AssertText(RichText.Strong("Note:") + " " + texts[7], MarkdownReader.OnlyText(Assert.IsType<QuoteBlock>(blocks[5])));
                AssertText(texts[8], MarkdownReader.OnlyText((ListItemBlock)Assert.Single(Assert.IsType<Markdig.Syntax.ListBlock>(blocks[6]))));
                AssertText(texts[9], MarkdownReader.Text(Assert.IsType<Markdig.Syntax.ParagraphBlock>(blocks[7])));
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Seed {Seed}, round {round}:\n{markdown}", exception);
            }
        }
    }

    // Pandoc 3.10 read 6,000 callouts of each form with text like this, and the paragraphs between them, with the same result.
    [Theory]
    [InlineData(CalloutForm.GitHub)]
    [InlineData(CalloutForm.Quarto)]
    public void RandomTextStaysInItsCallout(CalloutForm form)
    {
        const int Seed = 902;
        var random = new Random(Seed);
        string[] endings = [":::", "::::", ":::\n", "::: {.callout-note}", "> [!NOTE]", "[!WARNING]", "# a", "", "</div>"];
        for (var round = 0; round < 4_000; round++)
        {
            var text = round < endings.Length ? endings[round] : round % 2 is 0 ? HostileText.Next(random) : HostileText.NextStyled(random);
            var kind = (CalloutKind)(round / 2 % 2);
            var markdown = Written(form, page => page.Write(RichContent.Create(
                new ParagraphBlock("before"), new CalloutBlock(kind, text), new ParagraphBlock("after"))));

            try
            {
                var blocks = MarkdownReader.Blocks(markdown);
                Assert.Equal(3, blocks.Count);
                AssertText("before", MarkdownReader.Text(blocks[0]));
                AssertText("after", MarkdownReader.Text(blocks[2]));
                if (form is CalloutForm.Quarto)
                {
                    var callout = Assert.IsType<CustomContainer>(blocks[1]);
                    Assert.Equal([kind is CalloutKind.Note ? "callout-note" : "callout-warning"], callout.GetAttributes().Classes);
                    AssertText(text, MarkdownReader.OnlyText(callout));
                }
                else if (text.Runs.Length > 0)
                {
                    var alert = Assert.IsType<AlertBlock>(blocks[1]);
                    Assert.Equal(kind is CalloutKind.Note ? "NOTE" : "WARNING", alert.Kind.ToString());
                    AssertText(text, MarkdownReader.OnlyText(alert));
                }
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Seed {Seed}, round {round}:\n{markdown}", exception);
            }
        }
    }

    [Trait("Tier", "Slow")]
    [Fact]
    public void RandomCellsComeBackUnchangedAndTheTableKeepsItsShape()
    {
        const int Seed = 901;
        var random = new Random(Seed);

        // 2,500 tables of 20 cells, below headings of the same kind.
        for (var round = 0; round < 2_500; round++)
        {
            RichText[][] rows = [.. Enumerable.Range(0, 6).Select(_ => Enumerable.Range(0, 4).Select(Cell).ToArray())];
            var markdown = MarkdownContentWriter.Render(new TableBlock(rows[0].Select(text => new TableHeading(text)), rows[1..]));
            try
            {
                var cells = MarkdownReader.Cells(Assert.IsType<Table>(Assert.Single(MarkdownReader.Blocks(markdown))));
                Assert.Equal(6, cells.Length);

                // GitHub ends a cell at each pipe without a backslash, even inside code. Markdig does not, so count them.
                Assert.All(markdown.TrimEnd('\n').Split('\n'), line => Assert.Equal(5, CellEnd.Count(line)));
                for (var row = 0; row < rows.Length; row++)
                {
                    Assert.Equal(4, cells[row].Length);
                    for (var column = 0; column < 4; column++)
                    {
                        AssertText(rows[row][column], cells[row][column]);
                    }
                }
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Seed {Seed}, round {round}:\n{markdown}", exception);
            }
        }

        // Half of the cells are code. The rest are plain or have several styles.
        RichText Cell(int column) => column % 2 is 0 ? RichText.Code(HostileText.Next(random))
            : random.Next(20) is 0 ? RichText.Empty
            : random.Next(2) is 0 ? HostileText.Next(random) : HostileText.NextStyled(random);
    }

    private static string Written(CalloutForm form, Action<MarkdownContentWriter> write)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var page = new MarkdownContentWriter(output) { Callouts = form })
        {
            write(page);
        }

        return output.ToString();
    }

    private static void AssertText(RichText expected, RichText actual) =>
        Assert.Equal(HostileText.Shown(expected).Runs.AsEnumerable(), actual.Runs);

    private static void AssertLines(RichText[] expected, Markdig.Syntax.Block block)
    {
        var inlines = Assert.IsType<Markdig.Syntax.ParagraphBlock>(block).Inline!;
        Inline[] breaks = [.. inlines.Where(inline => inline is LineBreakInline)];
        Assert.Equal(expected.Length - 1, breaks.Length);
        Assert.All(breaks, inline => Assert.True(((LineBreakInline)inline).IsHard));

        // A line break stands between the lines, so read them as one text with a character that no other text has.
        foreach (var inline in breaks)
        {
            _ = inline.ReplaceBy(new LiteralInline("\n"));
        }

        AssertRuns(
            RichText.FromRuns([.. expected.SelectMany((line, index) => index is 0 ? HostileText.Shown(line).Runs : [new TextRun("\n"), .. HostileText.Shown(line).Runs])]),
            MarkdownReader.Text(block));

        static void AssertRuns(RichText expected, RichText actual) => Assert.Equal(expected.Runs.AsEnumerable(), actual.Runs);
    }

    private static void AssertCode(string expected, Markdig.Syntax.Block block)
    {
        var shown = DisplayText.Message(Encoding.UTF8, expected).ReplaceLineEndings("\n");
        var actual = block is HtmlBlock html
            ? System.Net.WebUtility.HtmlDecode(html.Lines.ToString().ReplaceLineEndings("\n")["<pre><code>".Length..^"</code></pre>".Length])
            : Assert.IsType<FencedCodeBlock>(block).Lines.ToString().ReplaceLineEndings("\n");
        Assert.Equal(LineBreaks.TrimLast(shown), actual);
    }


    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellEnd { get; }
}
