// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>Lines, paragraphs, headings and values, as every writer gets them.</summary>
public sealed class ContentWriterTests
{
    private static readonly TableBlock s_table = TableBlock.Create(ContentOptions.Default, [1], new ContentColumn<int>("n", n => n));

    [Theory]
    [InlineData("")]
    [InlineData("de-DE")]
    public void TheExampleInTheDesignGivesTheSameTextOnEveryMachine(string culture)
    {
        var (mean, rows) = (12.345, 1200);
        var text = InCulture.Run(culture, () => Written(page =>
        {
            page.WriteHeading(1, "Dose study");
            page.WriteLine($"The mean response is {mean:F2} in {rows} rows.");
            page.Write(new DoseSummary("Aspirin", 12.345, 10, 14.5));
        }));

        Assert.Equal(
            "Dose study\n==========\n\nThe mean response is 12.35 in 1200 rows.\n\nAspirin\n-------\n\nMean 12.35, 90% interval 10.00 to 14.50.\n",
            text);
    }

    [Fact]
    public void ACallerCanChooseAnotherCulture()
    {
        var german = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") };

        Assert.Equal("Mean 12,35 on 08.12.2026\n", Written(page => page.Write($"Mean {12.345:F2} on {new DateOnly(2026, 12, 8)}"), german));
        Assert.Equal("Mean 12,35\n", Written(page => page.WriteFormat($"Mean {12.345:F2}"), german));
    }

    [Fact]
    public void WriteLineEndsALineAndAnEmptyLineEndsAParagraph()
    {
        var recorder = Record(page =>
        {
            page.Write("one ");
            page.WriteLine("line");
            page.WriteLine("two");
            page.WriteLine();
            page.WriteLine();
            page.WriteLine("three\nfour\r\nfive\n\nsix");
        });

        Assert.Equal(["one line|two", "three|four|five", "six"], recorder);
    }

    [Fact]
    public void WriteTableUsesTheOptionsOfTheWriter()
    {
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE"), MaxDigits = 3 };
        (string Drug, double Mean)[] doses = [("Aspirin", 12.345), ("Codeine", 9)];

        var text = Written(page =>
        {
            page.Write("Doses:");
            page.WriteTable(doses, new("Drug", dose => dose.Drug), new("Mean", dose => dose.Mean));
        }, options);

        var table = TableBlock.Create(options, doses, new("Drug", dose => dose.Drug), new("Mean", dose => dose.Mean));
        Assert.Equal("Doses:\n\n" + Written(page => page.WriteBlock(table), options), text);
        Assert.Contains("Aspirin  12,3\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteTableWritesNothingIfTheTableCannotBeMade()
    {
        Assert.Equal("Doses\n", Written(page =>
        {
            page.Write("Doses");
            Assert.Throws<ArgumentException>("columns", () => page.WriteTable([1]));
        }));
    }

    [Fact]
    public void ALineBreakInsideAValueDoesNotStartALine()
    {
        var name = "a\nb";

        Assert.Equal(["x|a\nb"], Record(page => page.Write($"x\n{name}")));
        Assert.Equal(["x|a\nb"], Record(page => page.WriteFormat($"x\n{name}")));
        Assert.Equal(["a\nb"], Record(page => page.Write((RichText)name)));
        Assert.Equal("x\na\\nb\n", Written(page => page.Write($"x\n{name}")));
    }

    [Fact]
    public void AReaderSeesALineAsSoonAsItEnds()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var page = new TextContentWriter(output);
        page.WriteLine("Fitting");

        Assert.Equal("Fitting\n", output.ToString());
    }

    [Fact]
    public void ABlockEndsTheOpenLineAndParagraph()
    {
        Assert.Equal(["before", "TableBlock", "after"], Record(page =>
        {
            page.Write("before");
            page.Write(s_table);
            page.Write("after");
        }));
        Assert.Equal(["before", "TableBlock", "after"], Record(page =>
        {
            page.WriteLine("before");
            page.WriteLine(s_table);
            page.WriteLine("after");
        }));
    }

    [Fact]
    public void TextNumbersAndDatesJoinTheLine() =>
        Assert.Equal(["Mean 1.5 a 2026-12-08"], Record(page =>
        {
            page.Write("Mean ");
            page.Write(1.5);
            page.Write(' ');
            page.Write((object)"a");
            page.Write((object?)null);
            page.Write((string?)null);
            page.Write((object)(RichText)" ");
            page.Write(new DateTime(2026, 12, 8));
        }));

    [Fact]
    public void AHeadingInsideAValueGoesBelowTheLastHeadingOfTheCaller()
    {
        var content = RichContent.Create(new HeadingBlock(1, "a"), new HeadingBlock(3, "b"), new RawBlock("text/html", "", RichContent.Create(new HeadingBlock(2, "c"))));

        Assert.Equal(["#1 a", "#3 b", "raw #2 c"], Record(page => page.Write(content)));
        Assert.Equal(["#2 top", "#3 a", "#5 b", "raw #4 c", "#3 a", "#5 b", "raw #4 c"], Record(page =>
        {
            page.WriteHeading(2, "top");
            page.Write(content);
            page.Write(content);
        }));
        Assert.Equal(["#5 top", "#6 a", "#6 b", "raw #6 c", "#1 next", "#2 a", "#4 b", "raw #3 c"], Record(page =>
        {
            page.WriteBlock(new HeadingBlock(5, "top"));
            page.Write(content);
            page.WriteHeading(1, "next");
            page.Write(content);
        }));
    }

    [Fact]
    public void NestedAlternativesKeepTheirOrderAndStopAtTheWritersFormat()
    {
        var inner = new RawBlock("text/html", "<hr>", RichContent.Create(new HeadingBlock(1, "Title")));
        var content = RichContent.Create(new ParagraphBlock("first"), inner, new ParagraphBlock("last"));
        for (var depth = 0; depth < 10_000; depth++)
        {
            content = RichContent.Create(new RawBlock("application/xml", "<other/>", content));
        }

        var nested = content.Nest();
        Assert.Equal("first\n\nTitle\n-----\n\nlast\n", nested.ToString());
        Assert.Equal("first\n\n## Title\n\nlast\n", MarkdownContentWriter.Render(nested));
        Assert.Equal("<p>first</p>\n<hr>\n<p>last</p>\n", HtmlContentWriter.Render(nested));
    }

    [Fact]
    public void ACancellationStopsTheSearchForTheNextAlternative()
    {
        using var cancellation = new CancellationTokenSource();
        var empty = new RawBlock("text/html", "<hr>", RichContent.Empty);
        using var blocks = new RawBlock("text/html", "<hr>", RichContent.Create(s_table, empty)).Alternatives(cancellationToken: cancellation.Token).GetEnumerator();
        Assert.True(blocks.MoveNext());
        Assert.Same(s_table, blocks.Current);

        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => blocks.MoveNext());
    }

    [Fact]
    public void AHeadingHasALevelFrom1To6()
    {
        Assert.Throws<ArgumentOutOfRangeException>("level", () => Record(page => page.WriteHeading(0, "a")));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => new HeadingBlock(7, "a"));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => RichContent.Empty.Nest(-1));
        Assert.Equal(6, Assert.IsType<HeadingBlock>(RichContent.Create(new HeadingBlock(2, "a")).Nest(int.MaxValue).Blocks[0]).Level);
    }

    [Fact]
    public void ATableInsideALineThrowsAndSaysToCallWrite()
    {
        var sources = new object[] { s_table, RichContent.Create(s_table), new DoseSummary("a", 1, 2, 3), new CodeBlock("a") };
        foreach (var source in sources)
        {
            Action<ContentWriter>[] calls =
            [
                page => page.Write($"The data: {source}"),
                page => page.WriteFormat($"The data: {source}"),
                page => page.Write(page.Options.Text($"The data: {source}")),
                page => page.Write(TableBlock.Create(page.Options, [source], new ContentColumn<object>("a", value => value))),
            ];
            foreach (var call in calls)
            {
                using var output = new StringWriter();
                using var page = new TextContentWriter(output);

                Assert.Contains("Call Write", Assert.Throws<ArgumentException>(() => call(page)).Message, StringComparison.Ordinal);
                page.Dispose();
                Assert.Equal("", output.ToString());
            }
        }
    }

    [Fact]
    public void AValueWithOneParagraphCanGoInALine()
    {
        var value = RichContent.Create(new ParagraphBlock(RichText.Strong("ok")));

        Assert.Equal(["It is ok."], Record(page => page.Write($"It is {value}.")));
        Assert.Equal(["It is ."], Record(page => page.Write($"It is {RichContent.Empty}.")));
    }

    [Fact]
    public void AConstantInterpolatedStringCompiles()
    {
        // The compiler finds both overloads equally good here, unless one has a priority.
        Assert.Equal(["#1 a", "#2 b", "c", "d"], Record(page =>
        {
            page.WriteHeading(1, $"a");
            page.WriteBlock(new HeadingBlock(2, $"b"));
            page.WriteBlock(new ParagraphBlock($"c"));
            page.Write($"d");
        }));
        Assert.Equal("e", new CalloutBlock(CalloutKind.Note, $"e").Text.ToString());
    }

    [Fact]
    public void NothingIsWrittenIfAValueCannotGiveItsContent()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var page = new TextContentWriter(output);
        page.Write("open");
        Assert.Throws<InvalidOperationException>(() => page.Write(new Source(_ => throw new InvalidOperationException())));
        Assert.Throws<InvalidOperationException>(() => page.Write(new Source(_ => null!)));
        page.WriteLine(" line");

        Assert.Equal("open line\n", output.ToString());
    }

    [Fact]
    public void TheOutputStaysOpenByDefault()
    {
        using var output = new Output();
        var page = new TextContentWriter(output);
        page.Write("a");
        page.Dispose();
        page.Dispose();

        Assert.Equal((0, 1, "a\n"), (output.Closed, output.Flushed, output.ToString()));
    }

    [Fact]
    public void AnOutputThatTheCallerHandsOverIsClosedOnce()
    {
        using var output = new Output();
        var page = new TextContentWriter(output) { CloseOutput = true };
        page.Write("a");
        page.Dispose();
        page.Dispose();

        Assert.Equal((1, "a\n"), (output.Closed, output.ToString()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailureAtTheEndIsReportedAndTheOutputIsStillClosedOnce(bool failsToClose)
    {
        using var output = new Output { FailsToWrite = true, FailsToClose = failsToClose };
        var page = new TextContentWriter(output) { CloseOutput = true };
        page.Write("a");

        Assert.Equal("write", Assert.Throws<IOException>(page.Dispose).Message);
        page.Dispose();
        Assert.Equal(1, output.Closed);
        output.FailsToClose = false;
    }

    [Fact]
    public void AWriterThatHasEndedRefusesMore()
    {
        using var output = new StringWriter();
        var page = new TextContentWriter(output);
        page.Dispose();

        Assert.Throws<ObjectDisposedException>(() => page.Write("a"));
        Assert.Throws<ObjectDisposedException>(() => page.Write((object)1));
        Assert.Throws<ObjectDisposedException>(() => page.Write($"{1}"));
        Assert.Throws<ObjectDisposedException>(page.WriteLine);
        Assert.Throws<ObjectDisposedException>(() => page.WriteHeading(1, "a"));
    }

    private static string Written(Action<ContentWriter> action, ContentOptions? options = null)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new TextContentWriter(output, options))
        {
            action(page);
        }

        return output.ToString();
    }

    private static List<string> Record(Action<ContentWriter> action)
    {
        using var recorder = new Recorder();
        action(recorder);
        recorder.Dispose();
        return recorder.Blocks;
    }

    /// <summary>A writer from outside the library sees a whole paragraph at a time.</summary>
    private sealed class Recorder() : ContentWriter(TextWriter.Null, null)
    {
        public List<string> Blocks { get; } = [];

        protected override void WriteCore(Block block) => Blocks.Add(Describe(block));

        private static string Describe(Block block) => block switch
        {
            HeadingBlock heading => $"#{heading.Level} {heading.Text}",
            ParagraphBlock paragraph => string.Join('|', paragraph.Lines),
            RawBlock raw => "raw " + Describe(raw.Otherwise.Blocks[0]),
            _ => block.GetType().Name,
        };
    }

    private sealed class Source(Func<ContentOptions, RichContent> content) : IContentSource
    {
        public RichContent ToContent(ContentOptions options) => content(options);
    }

    private sealed class Output : StringWriter
    {
        public Output() => NewLine = "\n";

        public bool FailsToWrite { get; init; }

        public bool FailsToClose { get; set; }

        public int Closed { get; private set; }

        public int Flushed { get; private set; }

        public override void WriteLine(string? value)
        {
            if (FailsToWrite)
            {
                throw new IOException("write");
            }

            base.WriteLine(value);
        }

        public override void Flush() => Flushed++;

        protected override void Dispose(bool disposing)
        {
            Closed++;
            base.Dispose(disposing);
            if (FailsToClose)
            {
                throw new IOException("close");
            }
        }
    }
}
