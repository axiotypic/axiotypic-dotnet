// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.RegularExpressions;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

namespace Axiotypic.Content.Tests;

/// <summary>Each block on a terminal. The settings describe the terminal, so no test needs one.</summary>
public sealed partial class ConsoleContentWriterTests
{
    // Spaces, long words, wide characters, a letter with an accent, a picture of three people and a character to escape.
    private static readonly string[] s_pieces =
        [" ", " ", "a", "word", "incomprehensibilities", "東", "東京都", "ＡＢ", "e\u0301", "👨‍👩‍👧", "🇫🇷", "\u001B", "\u202E", "\n"];

    [Fact]
    public void EachBlockFitsTheTerminalAndHasItsStyle()
    {
        var content = RichContent.Create(
            new HeadingBlock(1, "A long title in 東京"),
            new HeadingBlock(2, "Second"),
            new ParagraphBlock("This is " + RichText.Strong("very important") + " and " + RichText.Emphasis("new") + "."),
            new ParagraphBlock(RichText.Code("x") + " " + RichText.Link("site", new Uri("https://a.example/"))),
            new ListBlock(ListKind.Numbered, "one two three four five", "six"),
            new CodeBlock("if a:\n\tb = 'cdefghijk'"),
            new CalloutBlock(CalloutKind.Warning, "Stop."),
            new ImageBlock("Points rise with the dose.", ImageSource.Svg(_ => throw new InvalidOperationException("No image is needed.")))
            {
                Title = "Dose",
            },
            new TableBlock([new("Name"), new("n", CellAlignment.End)], [[RichText.Strong("Aspirin and more"), "1"]]) { Title = "Doses" },
            new RawBlock("text/html", "<b>", RichContent.Create(new ParagraphBlock("other"))));

        Assert.Equal(
            """
            {BU}A long title in{/BU}
            {BU}東京{/BU}

            {B}Second{/B}

            This is {B}very{/B}
            {B}important{/B} and {U}new{/U}.

            x site
            (https://a.example
            /)

            1. one two three
               four five
            2. six

                if a:
                    b = 'cdefg
                hijk'

            {B}Warning:{/B} Stop.

            {B}Dose{/B}
            Points rise with
            the dose.

            {B}Doses{/B}

            Name             n
            ---------------  -
            {B}Aspirin and{/B}      1
            {B}more{/B}

            other

            """.ReplaceLineEndings("\n"),
            Marks(Write(content, new() { Width = 18, UsesEscapes = true })));
    }

    // This is what a console on Windows gets if it refuses escape sequences.
    [Fact]
    public void WithoutEscapesTheLinesStillWrapAndAHeadingIsUnderlined() =>
        Assert.Equal(
            "A long title\nin 東京\n============\n\nvery\nimportant\n",
            Write(
                RichContent.Create(new HeadingBlock(1, "A long title in 東京"), new ParagraphBlock(RichText.Strong("very important"))),
                new() { Width = 12 }));

    [Fact]
    public void ALineOfAParagraphAppearsAsSoonAsItEnds()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var page = new ConsoleContentWriter(output) { Terminal = new() { Width = 8, UsesEscapes = true } };
        page.Write("one two ");
        Assert.Equal("", output.ToString());
        page.WriteLine(RichText.Strong("three"));

        Assert.Equal("one two\n\e[1mthree\e[22m\n", output.ToString());
    }

    // Each column can have 10 characters, with two spaces between the columns.
    [Fact]
    public void NoLineIsWiderThanTheTerminalWhileEachColumnCanHaveTenCharacters()
    {
        var random = new Random(902);
        for (var width = 20; width <= 200; width++)
        {
            for (var columns = 1; (12 * columns) - 2 <= width; columns++)
            {
                var content = RichContent.Create(
                    RandomTable(random, columns, canDropColumns: false),
                    new HeadingBlock(1 + random.Next(6), RandomText(random)),
                    new ParagraphBlock(RandomText(random)),
                    new ListBlock(ListKind.Numbered, RandomText(random), RandomText(random)),
                    new CodeBlock($"{RandomText(random)}\n\t{RandomText(random)}\t{RandomText(random)}"),
                    new CalloutBlock(CalloutKind.Note, RandomText(random)),
                    new ImageBlock($"a{RandomText(random)}", ImageSource.Svg(_ => { })) { Title = $"b{RandomText(random)}" });

                AssertFits(width, WriteBothWays(content, width));
            }
        }
    }

    [Fact]
    public void ATableThatMayLoseColumnsFitsAndSaysHowManyItLeftOut()
    {
        var random = new Random(903);
        var dropped = 0;
        for (var width = 20; width <= 200; width++)
        {
            for (var columns = 1; columns <= 12; columns++)
            {
                var table = RandomTable(random, columns, canDropColumns: true);
                var text = WriteBothWays(RichContent.Create(table), width);
                AssertFits(width, text);

                // The headings follow the title and a blank line. Each is a number.
                var lines = text.Split('\n');
                string[] shown = lines[Array.IndexOf(lines, "") + 1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string[] kept = [.. shown.Where(heading => heading != "...")];
                var missing = columns - kept.Length;
                var words = text.ReplaceLineEndings(" ");
                if (missing is 0)
                {
                    Assert.DoesNotContain("...", shown);
                    Assert.DoesNotContain("not shown.", words, StringComparison.Ordinal);
                    continue;
                }

                dropped++;
                Assert.Contains($"{missing} of {columns} columns {(missing is 1 ? "does not fit and is" : "do not fit and are")} not shown.", words, StringComparison.Ordinal);

                // The first columns stay before the mark and the last ones after it.
                var first = Array.IndexOf(shown, "...");
                Assert.Equal((kept.Length + 1) / 2, first);
                Assert.Equal(
                    [.. Enumerable.Range(0, first), .. Enumerable.Range(columns - kept.Length + first, kept.Length - first)],
                    kept.Select(heading => int.Parse(heading, CultureInfo.InvariantCulture)));
            }
        }

        Assert.InRange(dropped, 500, 1500);
    }

    [Fact]
    public void ColumnsThatAreLeftOutHaveAMarkInTheirPlace()
    {
        var table = new TableBlock(
            [.. Enumerable.Range(1, 6).Select(number => new TableHeading(ContentOptions.Default.Text($"column {number}")))],
            [[.. Enumerable.Range(1, 6).Select(number => ContentOptions.Default.Text($"{number}"))]])
        {
            CanDropColumns = true,
            Notes = ["A note."],
            OmittedRows = new OmittedRows(1, 2),
        };

        Assert.Equal(
            """
            column 1  column 2  ...  column 6
            --------  --------  ---  --------
            1         2         ...  6
            (2 rows not shown)

            A note.
            3 of 6 columns do not fit and are
            not shown.

            """.ReplaceLineEndings("\n"),
            Write(RichContent.Create(table), new() { Width = 34 }));

        var all = Write(RichContent.Create(new TableBlock(table) { CanDropColumns = false }), new() { Width = 34 });
        Assert.Contains("column 3  column 4  column 5", all, StringComparison.Ordinal);
        Assert.Equal(TextContentWriter.Render(table), Write(RichContent.Create(table), new()));
    }

    [Theory]
    [InlineData(1, "1 ...", "5 of 6 columns are not shown.")]
    [InlineData(2, "1 ... 6", "4 of 6 columns are not shown.")]
    [InlineData(5, "1 2 3 ... 5 6", "1 of 6 columns is not shown.")]
    [InlineData(6, "1 2 3 4 5 6", null)]
    [InlineData(null, "1 2 3 4 5 6", null)]
    public void EveryWriterKeepsToTheMostColumns(int? most, string headings, string? note)
    {
        ArgumentNullException.ThrowIfNull(headings);
        var options = new ContentOptions { MaxColumns = most };
        var table = Numbered(6);

        var text = TextContentWriter.Render(table, options);

        var lines = text.Split('\n');
        Assert.Equal(headings, string.Join(' ', lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        Assert.Equal(note ?? "", lines[^2] is var last && last.EndsWith("shown.", StringComparison.Ordinal) ? last : "");
        Assert.Equal(text, Write(RichContent.Create(table), new() { Width = 200 }, options));

        var markdown = Markup(table, output => new MarkdownContentWriter(output, options)).Replace("\\", "", StringComparison.Ordinal);
        var html = Markup(table, output => new HtmlContentWriter(output, options));
        Assert.StartsWith($"| {headings.Replace(" ", " | ", StringComparison.Ordinal)} |\n", markdown, StringComparison.Ordinal);
        Assert.Equal(headings.Split(' ').Length, html.Split("<th ").Length - 1);
        Assert.Equal(note is { }, markdown.Contains("not shown", StringComparison.Ordinal));
        Assert.Equal(note is { }, html.Contains(note ?? "not shown", StringComparison.Ordinal));

        // A table without the mark keeps every column.
        var all = TextContentWriter.Render(new TableBlock(table) { CanDropColumns = false }, options);
        Assert.Equal(TextContentWriter.Render(table, new() { MaxColumns = null }), all);
    }

    [Theory]
    [InlineData(100, 200, "100 of 200 columns are not shown.")]
    [InlineData(40, 200, "do not fit and are not shown.")]
    public void ATerminalAppliesTheLimitAndItsWidthInOneNote(int most, int columns, string note)
    {
        // The headings of 100 columns take fewer than 600 characters, and those of 40 take more than 60.
        var text = Write(RichContent.Create(Numbered(columns)), new() { Width = most is 100 ? 600 : 60 }, new() { MaxColumns = most });

        Assert.Contains(note, text.ReplaceLineEndings(" "), StringComparison.Ordinal);
        Assert.Single(text.Split("not shown."), part => part.Contains("...", StringComparison.Ordinal));
        AssertFits(most is 100 ? 600 : 60, text);
    }

    [Fact]
    public void EveryWriterGivesTheSameNotesInTheSameOrder()
    {
        var table = new TableBlock(Numbered(6)) { Title = "Wide", Notes = ["A note"], RoundedDigits = 6, OmittedRows = new OmittedRows(1, 2) };
        var options = new ContentOptions { MaxColumns = 2 };
        string[] parts = ["Wide", "...", "2 rows not shown", "A note", "Some numbers are rounded", "4 of 6 columns are not shown"];

        foreach (var text in new[]
        {
            TextContentWriter.Render(table, options),
            Markup(table, output => new MarkdownContentWriter(output, options)).Replace("\\", "", StringComparison.Ordinal),
            Markup(table, output => new HtmlContentWriter(output, options)),
        })
        {
            var places = parts.Select(part => text.IndexOf(part, StringComparison.Ordinal)).ToArray();
            Assert.DoesNotContain(-1, places);
            Assert.Equal(places.Order(), places);
        }
    }

    [Fact]
    public void ATableThatShowsOnlyItsEmptyTextHasNoNoteAboutColumns()
    {
        var table = new TableBlock(Numbered(6).Columns, []) { CanDropColumns = true, EmptyText = "Nothing" };
        var options = new ContentOptions { MaxColumns = 2 };

        Assert.Equal("Nothing\n", TextContentWriter.Render(table, options));
        Assert.Equal("Nothing\n", Markup(table, output => new MarkdownContentWriter(output, options)));
        Assert.DoesNotContain("not shown", Markup(table, output => new HtmlContentWriter(output, options)), StringComparison.Ordinal);
    }

    private static string Markup(TableBlock table, Func<TextWriter, ContentWriter> create)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = create(output))
        {
            page.Write(table);
        }

        return output.ToString();
    }

    private static TableBlock Numbered(int columns) => new(
        Enumerable.Range(1, columns).Select(number => new TableHeading(ContentOptions.Default.Text($"{number}"))),
        [Enumerable.Range(1, columns).Select(number => ContentOptions.Default.Text($"{number}"))])
    {
        CanDropColumns = true,
    };

    [Trait("Tier", "Slow")]
    [Fact]
    public void NoEscapeCharacterOfAValueReachesTheTerminal()
    {
        const string Active = "\u001B\u001B\u001B\u009B\u0007\r\n\b\u202E\u2066\uD800\0";
        string[] sequences = ["\e[1m", "\e[22m", "\e[4m", "\e[2J", "\e]8;;https://a.example/\e\\", "\e]0;title\a"];
        var random = new Random(904);

        // Each round writes 10 strings. A string stands in one place.
        for (var round = 0; round < 20_000; round++)
        {
            string[] values = [.. Enumerable.Range(0, 10).Select(_ => RandomValue())];
            var link = new Uri("https://a.example/" + Uri.EscapeDataString(values[9].Replace("\uD800", "", StringComparison.Ordinal)));
            var content = RichContent.Create(
                new ParagraphBlock(RichText.Strong(values[0]) + RichText.Emphasis(values[1])),
                new ListBlock(ListKind.Bulleted, values[2]),
                new CodeBlock(values[3]),
                new CalloutBlock(CalloutKind.Note, RichText.Link(values[4], link)),
                new TableBlock([new(values[5])], [[RichText.Strong(values[6])]]) { Title = values[7], Notes = [values[8]] },
                new HeadingBlock(1, values[9]));
            var plain = Write(content, new() { Width = 30 });
            var styled = Write(content, new() { Width = 30, UsesEscapes = true });

            Assert.DoesNotContain(plain, character => IsActive(character));

            // Without the sequences of the writer, the text is the same. The heading comes last, and only plain text has its line.
            var text = Sequence.Replace(styled, "");
            Assert.StartsWith(text, plain, StringComparison.Ordinal);
            Assert.DoesNotContain(plain[text.Length..].TrimEnd('\n'), character => character is not '=');
        }

        string RandomValue()
        {
            var value = new StringBuilder();
            for (var count = random.Next(1, 8); count > 0; count--)
            {
                _ = random.Next(3) switch
                {
                    0 => value.Append(Active[random.Next(Active.Length)]),
                    1 => value.Append(sequences[random.Next(sequences.Length)]),
                    _ => value.Append((char)random.Next(1, 0x3000)),
                };
            }

            return value.Append('\e').ToString();
        }

        static bool IsActive(char character) =>
            (char.IsControl(character) && character is not '\n') || character is '\u202E' or '\u2066' || char.IsSurrogate(character);
    }

    [Fact]
    public void ThePlainTextOfAWriterWithNoTerminalIsThatOfATextContentWriter()
    {
        var random = new Random(905);
        foreach (var encoding in new[] { Encoding.UTF8, Encoding.Latin1, CodePagesEncodingProvider.Instance.GetEncoding(437)! })
        {
            for (var trial = 0; trial < 200; trial++)
            {
                var content = RichContent.Create(
                    new HeadingBlock(1 + random.Next(6), RandomText(random)),
                    new ParagraphBlock(RandomText(random)),
                    new ListBlock(ListKind.Numbered, RandomText(random)),
                    new CodeBlock($"\t{RandomText(random)}"),
                    RandomTable(random, 20, canDropColumns: true));

                Assert.Equal(
                    Bytes(encoding, output => new TextContentWriter(output), content),
                    Bytes(encoding, output => new ConsoleContentWriter(output), content));
            }
        }

        static byte[] Bytes(Encoding encoding, Func<TextWriter, ContentWriter> open, RichContent content)
        {
            using var bytes = new MemoryStream();
            using (var output = new StreamWriter(bytes, encoding))
            using (var page = open(output))
            {
                page.WriteLine("A line");
                page.Write(content);
            }

            return bytes.ToArray();
        }
    }

    // In code page 437 an arrow to the left is the escape character.
    [Fact]
    public void ACharacterThatTheTerminalLacksIsReplacedInTheTextOfAWriterInMemory()
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(437)!;
        var content = RichContent.Create(new ParagraphBlock(RichText.Strong("←[31mé 東京")));

        Assert.Equal("\e[1m\\u2190[31mé ??\e[22m\n", Write(content, new() { Encoding = encoding, UsesEscapes = true }));
    }

    [Fact]
    public void WrappingAndAlignmentAccountForBothEncodings()
    {
        using var bytes = new MemoryStream();
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("he-IL") };
        using (var page = new ConsoleContentWriter(new StreamWriter(bytes, Encoding.Latin1) { NewLine = "\n" }, options)
        {
            CloseOutput = true,
            Terminal = new() { Encoding = Encoding.UTF8, Width = 7 },
        })
        {
            page.WriteLine(-1.5);
            page.WriteBlock(new CodeBlock("東京"));
            page.WriteBlock(new TableBlock([new("A"), new("B")], [["東京", "é"]]));
        }

        Assert.Equal("-1.5\n\n    ??\n\nA   B\n--  -\n??  é\n", Encoding.Latin1.GetString(bytes.ToArray()));
    }

    [Fact]
    public void SettingsWithoutAnEncodingUseThatOfTheOutput()
    {
        using var bytes = new MemoryStream();
        using (var page = new ConsoleContentWriter(new StreamWriter(bytes, Encoding.Latin1) { NewLine = "\n" })
        {
            CloseOutput = true,
            Terminal = new() { Width = 5 },
        })
        {
            page.Write("東京 né");
        }

        Assert.Equal("?? né\n", Encoding.Latin1.GetString(bytes.ToArray()));
    }

    [Fact]
    public void AMissingTerminalIsRefused() =>
        Assert.Throws<ArgumentNullException>("value", () => new ConsoleContentWriter(TextWriter.Null) { Terminal = null! });

    private static string Write(RichContent content, TerminalSettings terminal, ContentOptions? options = null)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output, options) { Terminal = terminal, Files = SavedFiles.Never })
        {
            page.Write(content);
        }

        return output.ToString();
    }

    /// <summary>The text without styles, after a check that both forms fit.</summary>
    private static string WriteBothWays(RichContent content, int width)
    {
        AssertFits(width, Sequence.Replace(Write(content, new() { Width = width, UsesEscapes = true }), ""));
        return Write(content, new() { Width = width });
    }

    private static void AssertFits(int width, string text)
    {
        foreach (var line in text.Split('\n'))
        {
            Assert.True(DisplayText.Width(line) <= width, $"This line takes more than {width} columns:\n{line}\nin:\n{text}");
        }
    }

    private static TableBlock RandomTable(Random random, int columns, bool canDropColumns) =>
        new(
            Enumerable.Range(0, columns).Select(column => new TableHeading(ContentOptions.Default.Text($"{column}"), (CellAlignment)random.Next(2))),
            Enumerable.Range(0, 3).Select(_ => Enumerable.Range(0, columns).Select(_ => RandomText(random))))
        {
            Title = "Title " + RandomText(random),
            Notes = [RandomText(random)],
            RoundedDigits = 6,
            OmittedRows = new OmittedRows(1, 1_000_000),
            CanDropColumns = canDropColumns,
        };

    /// <summary>Text whose parts have each style.</summary>
    private static RichText RandomText(Random random) => RichText.FromRuns(
        [.. Enumerable.Range(0, random.Next(4)).Select(_ => new TextRun(
            string.Concat(Enumerable.Range(0, random.Next(1, 7)).Select(_ => s_pieces[random.Next(s_pieces.Length)])),
            (RunStyle)random.Next(4),
            random.Next(8) is 0 ? new Uri("https://a.example/a-long-address") : null))]);

    private static string Marks(string text) => text
        .Replace("\e[1;4m", "{BU}", StringComparison.Ordinal).Replace("\e[22;24m", "{/BU}", StringComparison.Ordinal)
        .Replace("\e[1m", "{B}", StringComparison.Ordinal).Replace("\e[22m", "{/B}", StringComparison.Ordinal)
        .Replace("\e[4m", "{U}", StringComparison.Ordinal).Replace("\e[24m", "{/U}", StringComparison.Ordinal);

    /// <summary>The only sequences that the writer makes.</summary>
    [GeneratedRegex(@"\x1B\[(1|4|1;4|22|24|22;24)m")]
    private static partial Regex Sequence { get; }
}
