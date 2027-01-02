// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>A report that shows each block when the program writes it and keeps the sections in the order of the document.</summary>
public sealed class ContentReportTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("axiotypic-content-").FullName;
    private readonly StringWriter _shown = new() { NewLine = "\n" };
    private readonly ContentWriter _live;
    private readonly ContentReport _report;

    public ContentReportTests()
    {
        _live = new TextContentWriter(_shown);
        _report = new ContentReport("Study", _live);
    }

    private string Images => Path.Combine(_root, "images");

    public void Dispose()
    {
        _live.Dispose();
        _shown.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void TheDocumentHasTheOrderOfTheSectionsAndTheLiveViewThatOfTheProgram()
    {
        var a = _report.AddSection("A");
        var b = _report.AddSection("B");
        b.WriteLine("b1");
        a.WriteLine("a1");
        b.WriteLine();
        b.WriteLine("b2");

        Assert.Equal(
            """
            Study
            =====

            B
            -

            b1

            A
            -

            a1

            B (continued)
            -------------

            b2

            """.ReplaceLineEndings("\n"),
            _shown.ToString());
        Assert.Equal("# Study\n\n## A\n\na1\n\n## B\n\nb1\n\nb2\n", MarkdownContentWriter.Render(_report));
        Assert.Equal(
            "<h1>Study</h1>\n<h2>A</h2>\n<p>a1</p>\n<h2>B</h2>\n<p>b1</p>\n<p>b2</p>\n", HtmlContentWriter.Render(_report));
    }

    [Fact]
    public void EveryKindOfBlockAppearsOnceInEachPlace()
    {
        var b = _report.AddSection("B");
        b.WriteLine("a line");
        b.Write($"a number {1.5}");
        b.WriteHeading(3, "a heading");
        b.Write(new DoseSummary("a value", 1, 0, 2));
        b.WriteTable(["a row"], new ContentColumn<string>("a column", row => row));
        b.WriteBlock(new ListBlock(ListKind.Bulleted, "an item"));
        b.WriteBlock(new CodeBlock("some code"));
        b.WriteBlock(new EquationBlock(@"\text{formula}"));
        b.WriteBlock(new CalloutBlock(CalloutKind.Warning, "a warning"));
        b.WriteBlock(Figure("a title"));
        b.WriteBlock(new RawBlock("application/xml", "<other/>", RichContent.Create(new ParagraphBlock("an alternative"))));

        string[] texts =
        [
            "Study", "B", "a line", "a number 1.5", "a heading", "a value", "a row", "a column", "an item", "some code", "formula",
            "a warning", "a title", "an alternative",
        ];
        Assert.All(
            [_shown.ToString(), TextContentWriter.Render(_report), MarkdownContentWriter.Render(_report), HtmlContentWriter.Render(_report)],
            text => Assert.All(texts, part => Assert.Equal(2, text.Split(part).Length)));
        Assert.Equal(_shown.ToString(), TextContentWriter.Render(_report));
    }

    [Fact]
    public void AReaderSeesALineAsSoonAsItEnds()
    {
        var a = _report.AddSection("A");
        a.Write("Fitting");
        Assert.Equal("Study\n=====\n", _shown.ToString());

        a.WriteLine();
        Assert.EndsWith("\n\nA\n-\n\nFitting\n", _shown.ToString(), StringComparison.Ordinal);

        a.WriteLine("Done");
        Assert.EndsWith("\n\nA\n-\n\nFitting\nDone\n", _shown.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AParagraphStaysOpenWhileTheProgramWritesToAnotherSection()
    {
        var a = _report.AddSection("A");
        var b = _report.AddSection("B");
        a.WriteLine("a1");
        b.WriteLine("b1");

        // This ends the paragraph in A, and must not end the one that the live view has open, which is in B.
        a.WriteLine();
        b.WriteLine("b2");
        a.WriteLine("a2");

        Assert.Equal("# Study\n\n## A\n\na1\n\na2\n\n## B\n\nb1\\\nb2\n", MarkdownContentWriter.Render(_report));
        Assert.EndsWith("\nB\n-\n\nb1\nb2\n\nA (continued)\n-------------\n\na2\n", _shown.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A live view in HTML keeps a paragraph until it ends, and its output has a buffer.</summary>
    [Fact]
    public void AReaderSeesAParagraphOfASectionWhenTheProgramEndsItAndFlushesTheOutput()
    {
        using var stream = new MemoryStream();
        using var output = new StreamWriter(stream) { NewLine = "\n" };
        using var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        a.EndParagraph();
        a.WriteLine("a1");
        a.Write("a2");
        output.Flush();
        const string Start = "<h1>Study</h1>\n";
        Assert.Equal(Start + "<h2>A</h2>\n", Shown());

        a.EndParagraph();
        Assert.Equal(Start + "<h2>A</h2>\n", Shown());
        output.Flush();
        const string First = Start + "<h2>A</h2>\n<p>a1<br>\na2</p>\n";
        Assert.Equal(First, Shown());

        a.EndParagraph();
        output.Flush();
        Assert.Equal(First, Shown());

        a.Write("a3");
        a.EndParagraph();
        output.Flush();
        Assert.Equal(First + "<p>a3</p>\n", Shown());
        Assert.Equal(Shown(), HtmlContentWriter.Render(report));

        string Shown() => System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The order that the guide gives for a message that only the live view gets.</summary>
    [Fact]
    public void AMessageBetweenTwoParagraphsOfASectionStaysWhole()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        a.WriteLine("a1");
        a.EndParagraph();
        live.Write("50");
        live.Write("%");
        live.EndParagraph();
        a.WriteLine("a2");
        a.EndParagraph();

        Assert.Equal("<h1>Study</h1>\n<h2>A</h2>\n<p>a1</p>\n<p>50%</p>\n<p>a2</p>\n", output.ToString());
        Assert.Equal("<h1>Study</h1>\n<h2>A</h2>\n<p>a1</p>\n<p>a2</p>\n", HtmlContentWriter.Render(report));
    }

    [Fact]
    public void ASectionEndsOnlyItsOwnParagraph()
    {
        var a = _report.AddSection("A");
        var b = _report.AddSection("B");
        a.WriteLine("a1");
        b.WriteLine("b1");
        a.EndParagraph();
        b.WriteLine("b2");
        b.EndParagraph();
        b.WriteLine("b3");
        _live.Dispose();

        // The document still gets the end of a paragraph after the live view has ended.
        b.EndParagraph();
        b.WriteLine("b4");

        Assert.Equal("# Study\n\n## A\n\na1\n\n## B\n\nb1\\\nb2\n\nb3\n\nb4\n", MarkdownContentWriter.Render(_report));
        Assert.EndsWith("\nA\n-\n\na1\n\nB\n-\n\nb1\nb2\n\nb3\n", _shown.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A program that ends without a last <c>WriteLine</c> must not lose the text, on the terminal or in the file.</summary>
    [Fact]
    public void AnOpenLineIsInTheDocumentAndTheLiveView()
    {
        var a = _report.AddSection("A");
        a.WriteLine("one");
        a.Write("two");

        Assert.Equal("# Study\n\n## A\n\none\\\ntwo\n", MarkdownContentWriter.Render(_report));
        Assert.Equal("# Study\n\n## A\n\none\\\ntwo\n", MarkdownContentWriter.Render(_report));
        Assert.EndsWith("\none\ntwo\n", _shown.ToString(), StringComparison.Ordinal);

        // The paragraph is still open, so a report that is saved early reads the same at the end.
        a.WriteLine("three");
        Assert.Equal("# Study\n\n## A\n\none\\\ntwo\\\nthree\n", MarkdownContentWriter.Render(_report));
        Assert.EndsWith("\none\ntwo\nthree\n", _shown.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ASectionWithNoContentAppearsNowhere()
    {
        var empty = _report.AddSection("Empty");
        empty.WriteLine();
        empty.Write((object?)null);
        empty.Write(RichContent.Empty);
        empty.WriteLine("");
        empty.EndParagraph();
        empty.WriteBlock(new ListBlock(ListKind.Bulleted));
        empty.WriteBlock(new ParagraphBlock(""));
        _report.AddSection("Full").WriteLine("a");

        Assert.Equal("# Study\n\n## Full\n\na\n", MarkdownContentWriter.Render(_report));
        Assert.Equal("Study\n=====\n\nFull\n----\n\na\n", _shown.ToString());
    }

    [Fact]
    public void AReportCanBePartOfAnother()
    {
        var a = _report.AddSection("A");
        a.Write(RichContent.Create(new HeadingBlock(1, "Value")));
        a.WriteHeading(3, "Part");
        a.Write(RichContent.Create(new HeadingBlock(1, "Value")));

        Assert.Equal("# Study\n\n## A\n\n### Value\n\n### Part\n\n#### Value\n", MarkdownContentWriter.Render(_report));

        using var output = new StringWriter { NewLine = "\n" };
        using (var page = new MarkdownContentWriter(output))
        {
            page.WriteHeading(1, "All studies");
            page.Write(_report);
        }

        Assert.Equal(
            "# All studies\n\n## Study\n\n### A\n\n#### Value\n\n#### Part\n\n##### Value\n", output.ToString());
    }

    [Fact]
    public void ASectionHasTheOptionsOfTheLiveWriter()
    {
        var german = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") };
        using var live = new TextContentWriter(TextWriter.Null, german);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        a.WriteLine($"{1.5}");

        Assert.Same(german, a.Options);
        Assert.Equal("# Study\n\n## A\n\n1,5\n", MarkdownContentWriter.Render(report));
    }

    [Fact]
    public void TheWriterOfTheDocumentAddsItsOwnCountsAndItsFormattersSeeOnlyTheReport()
    {
        var german = new ContentOptions
        {
            FormatProvider = CultureInfo.GetCultureInfo("de-DE"),
            Formatters = ContentFormatters.Empty.With<object>((value, inner) => inner.GetContent(value).Add(new ParagraphBlock("note"))),
        };
        using var live = new TextContentWriter(TextWriter.Null, german);
        var report = new ContentReport("Report", live);
        report.AddSection("Rows").Write(new TableBlock([new TableHeading("a")], [[german.Text($"{1.5:F1}")]]) { OmittedRows = new OmittedRows(1, 2980) });

        const string Start = "Report\n======\n\nRows\n----\n\na\n---\n1,5\n";
        Assert.Equal(Start + "(2,980 rows not shown)\n\nnote\n", TextContentWriter.Render(report));
        Assert.Equal(Start + "(2.980 rows not shown)\n\nnote\n\nnote\n", TextContentWriter.Render(report, german));
    }

    [Fact]
    public void WhatTheProgramWritesToTheLiveViewIsNotInTheDocument()
    {
        var a = _report.AddSection("A");
        a.WriteLine("a1");
        _live.WriteLine();
        _live.WriteLine("Please wait.");
        a.WriteLine();
        a.WriteLine("a2");

        Assert.Equal("# Study\n\n## A\n\na1\n\na2\n", MarkdownContentWriter.Render(_report));
        Assert.EndsWith("\na1\n\nPlease wait.\n\na2\n", _shown.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AMessageOfTheProgramDoesNotJoinTheFirstParagraphOfASection()
    {
        var a = _report.AddSection("A");
        a.WriteBlock(new CodeBlock("x"));
        _live.WriteLine("Please wait.");
        a.WriteLine("a1");

        Assert.EndsWith("\n\nPlease wait.\n\na1\n", _shown.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A long calculation must not be lost because the terminal has ended.</summary>
    [Fact]
    public void AfterTheLiveViewEndsTheDocumentStillGetsEverything()
    {
        var a = _report.AddSection("A");
        a.WriteLine("a1");
        a.Write("a2");
        _live.Dispose();
        var shown = _shown.ToString();
        Assert.Equal("# Study\n\n## A\n\na1\\\na2\n", MarkdownContentWriter.Render(_report));

        a.WriteBlock(new CodeBlock("x"));
        _report.AddSection("B").Write("b");
        Assert.Equal("# Study\n\n## A\n\na1\\\na2\n\n```\nx\n```\n\n## B\n\nb\n", MarkdownContentWriter.Render(_report));
        Assert.Equal(shown, _shown.ToString());
        Assert.Throws<ObjectDisposedException>(() => new ContentReport("Study", _live));
    }

    [Fact]
    public void ASectionThatTheProgramDisposesOfKeepsItsContentAndTakesNoMore()
    {
        ContentWriter kept;
        using (var a = _report.AddSection("A"))
        {
            a.Write("a1");
            kept = a;
        }

        Assert.Throws<ObjectDisposedException>(() => kept.WriteLine("a2"));
        Assert.Throws<ObjectDisposedException>(kept.EndParagraph);
        Assert.Equal("# Study\n\n## A\n\na1\n", MarkdownContentWriter.Render(_report));
        Assert.EndsWith("\na1\n", _shown.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ABlockThatTheLiveViewCannotShowIsNotInTheDocument()
    {
        var output = new StringWriter { NewLine = "\n" };
        using var live = new ConsoleContentWriter(output) { Files = SavedFiles.Always, FileDirectory = Images };
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        a.WriteLine("before");
        Assert.Throws<InvalidOperationException>(() => a.Write(Failure()));
        a.WriteLine("after");

        Assert.Equal("# Study\n\n## A\n\nbefore\n\nafter\n", MarkdownContentWriter.Render(report));
        Assert.EndsWith("\nA\n-\n\nbefore\n\nafter\n", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A writer of HTML keeps a paragraph until it ends, so the error comes after the calls that wrote the lines.</summary>
    [Fact]
    public void AParagraphThatTheLiveViewRejectsAtItsEndIsNowhere()
    {
        using var output = new FailingOutput();
        using var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        var b = report.AddSection("B");
        a.WriteLine("rejected");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(a.WriteLine);
        b.WriteLine("b1");
        b.WriteLine();

        Assert.Equal("<h1>Study</h1>\n<h2>A</h2>\n<h2>B</h2>\n<p>b1</p>\n", output.ToString());
        Assert.Equal("# Study\n\n## B\n\nb1\n", MarkdownContentWriter.Render(report));

        a.WriteLine("a1");
        a.WriteLine();
        Assert.EndsWith("\n<h2>A (continued)</h2>\n<p>a1</p>\n", output.ToString(), StringComparison.Ordinal);
        Assert.Equal("# Study\n\n## A\n\na1\n\n## B\n\nb1\n", MarkdownContentWriter.Render(report));
    }

    /// <summary>The heading of B ends the paragraph of A in the live view, so a call to B gets the error and writes nothing.</summary>
    [Fact]
    public void AParagraphThatTheLiveViewRejectsInACallToAnotherSectionIsNowhere()
    {
        using var output = new FailingOutput();
        using var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        var b = report.AddSection("B");
        a.WriteLine("rejected");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(() => b.WriteLine("lost"));
        Assert.Equal("# Study\n", MarkdownContentWriter.Render(report));

        b.WriteLine("b1");
        b.WriteLine();
        Assert.Equal("<h1>Study</h1>\n<h2>A</h2>\n<h2>B</h2>\n<p>b1</p>\n", output.ToString());
        Assert.Equal("# Study\n\n## B\n\nb1\n", MarkdownContentWriter.Render(report));

        // The paragraph of A never ended in A itself, and must not come back when it does.
        a.WriteLine("a1");
        a.WriteLine();
        Assert.EndsWith("\n<h2>A (continued)</h2>\n<p>a1</p>\n", output.ToString(), StringComparison.Ordinal);
        Assert.Equal("# Study\n\n## A\n\na1\n\n## B\n\nb1\n", MarkdownContentWriter.Render(report));
    }

    /// <summary>The program can end the paragraph of a section with a call to the live writer, which then gets the error.</summary>
    [Fact]
    public void AParagraphThatTheLiveViewRejectsInACallToTheLiveWriterIsNowhere()
    {
        using var output = new FailingOutput();
        using var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        a.WriteLine("rejected");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(live.WriteLine);

        // The next line is the first one of its paragraph again, so it must not join a message of the program.
        live.WriteLine("Please wait.");
        a.WriteLine("a1");
        a.WriteLine();

        Assert.Equal("<h1>Study</h1>\n<h2>A</h2>\n<p>Please wait.</p>\n<p>a1</p>\n", output.ToString());
        Assert.Equal("# Study\n\n## A\n\na1\n", MarkdownContentWriter.Render(report));
    }

    /// <summary>Another section can divide a paragraph in the live view. The document keeps the part that the reader has seen.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyThePartOfAParagraphThatTheLiveViewRejectsIsMissing(bool endsInItsOwnSection)
    {
        using var output = new FailingOutput();
        using var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        var b = report.AddSection("B");
        a.WriteLine("a1");
        b.WriteLine("b1");
        a.WriteLine("rejected");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(endsInItsOwnSection ? a.WriteLine : () => b.WriteLine("lost"));

        Assert.Equal(
            "<h1>Study</h1>\n<h2>A</h2>\n<p>a1</p>\n<h2>B</h2>\n<p>b1</p>\n<h2>A (continued)</h2>\n", output.ToString());
        Assert.Equal("# Study\n\n## A\n\na1\n\n## B\n\nb1\n", MarkdownContentWriter.Render(report));
    }

    /// <summary>The paragraph of A reaches the live view before the heading of B fails.</summary>
    [Fact]
    public void AHeadingThatFailsDoesNotRemoveTheParagraphBeforeIt()
    {
        using var output = new FailingOutput();
        using var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        a.WriteLine("a1");
        output.FailsOnceAt = "<h2>";
        Assert.Throws<IOException>(() => report.AddSection("B").WriteLine("lost"));

        Assert.Equal("<h1>Study</h1>\n<h2>A</h2>\n<p>a1</p>\n", output.ToString());
        Assert.Equal("# Study\n\n## A\n\na1\n", MarkdownContentWriter.Render(report));
    }

    /// <summary>A live view of text has shown each line, so an error at the end of the paragraph is not about them.</summary>
    [Fact]
    public void AnErrorAfterALiveViewOfTextHasShownAParagraphKeepsTheParagraph()
    {
        using var output = new FailingOutput();
        using var live = new TextContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        a.WriteLine("a1");
        live.Write("Please wait.");
        output.FailsOnceAt = "Please";
        Assert.Throws<IOException>(a.WriteLine);
        a.WriteLine("a2");

        Assert.Equal("Study\n=====\n\nA\n-\n\na1\n\na2\n", output.ToString());
        Assert.Equal("# Study\n\n## A\n\na1\n\na2\n", MarkdownContentWriter.Render(report));
    }

    /// <summary>A section can be the live view of another report.</summary>
    [Fact]
    public void AReportInsideASectionAlsoLosesAParagraphThatTheLiveViewRejects()
    {
        using var output = new FailingOutput();
        using var live = new HtmlContentWriter(output);
        var outer = new ContentReport("All studies", live);
        var a = outer.AddSection("A");
        var inner = new ContentReport("Study", a);
        inner.AddSection("Part").WriteLine("rejected");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(() => outer.AddSection("B").WriteLine("lost"));

        Assert.Equal("# Study\n", MarkdownContentWriter.Render(inner));
        Assert.DoesNotContain("rejected", MarkdownContentWriter.Render(outer), StringComparison.Ordinal);
    }

    /// <summary>A section that is a live view ends here, and the report that it shows goes on without it.</summary>
    [Fact]
    public void AReportKeepsTheParagraphThatFailsWhileTheSectionThatShowsItEnds()
    {
        using var output = new FailingOutput();
        using var live = new HtmlContentWriter(output);
        var outer = new ContentReport("All studies", live);
        var a = outer.AddSection("A");
        var inner = new ContentReport("Study", a);
        var part = inner.AddSection("Part");

        // A report at a third level does not depend on the section that ends either.
        var innermost = new ContentReport("Detail", part);
        var detail = innermost.AddSection("Values");
        detail.WriteLine("rejected");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(() => part.WriteHeading(3, "lost"));

        detail.WriteLine("kept");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(a.Dispose);
        detail.WriteLine("after");

        Assert.Equal("# Detail\n\n## Values\n\nkept\\\nafter\n", MarkdownContentWriter.Render(innermost));
        Assert.EndsWith("\n\nkept\\\nafter\n", MarkdownContentWriter.Render(inner), StringComparison.Ordinal);
        Assert.DoesNotContain("kept", MarkdownContentWriter.Render(outer), StringComparison.Ordinal);
        Assert.DoesNotContain("rejected", MarkdownContentWriter.Render(inner), StringComparison.Ordinal);
    }

    /// <summary>A line that only the document gets must not hide the rejected one before it.</summary>
    [Fact]
    public void ARejectedParagraphStaysOutAfterTheLiveViewEnds()
    {
        using var output = new FailingOutput();
        var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        a.WriteLine("rejected");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(() => report.AddSection("B").WriteLine("lost"));
        live.Dispose();
        a.WriteLine("a1");

        Assert.Equal("# Study\n\n## A\n\na1\n", MarkdownContentWriter.Render(report));
    }

    /// <summary>The documentation says to write the whole line again after an error, and not only the last call.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnErrorAlsoLosesTheOpenLineOfTheSectionThatGetsIt(bool endsInASave)
    {
        using var output = new FailingOutput();
        using var live = new HtmlContentWriter(output);
        var report = new ContentReport("Study", live);
        var a = report.AddSection("A");
        var b = report.AddSection("B");
        a.WriteLine("rejected");
        b.Write("one ");
        output.FailsOnceAt = "<p>";
        Assert.Throws<IOException>(endsInASave ? () => MarkdownContentWriter.Render(report) : () => b.WriteLine("two"));

        b.Write("one ");
        b.WriteLine("two");
        b.WriteLine();
        Assert.Equal("<h1>Study</h1>\n<h2>A</h2>\n<h2>B</h2>\n<p>one two</p>\n", output.ToString());
        Assert.Equal("# Study\n\n## B\n\none two\n", MarkdownContentWriter.Render(report));
    }

    /// <summary>Plain text does not make the image, so it first fails in the document.</summary>
    [Fact]
    public void ABlockThatFailsWhileADocumentIsSavedKeepsTheOldFiles()
    {
        var folder = new ImageFolder(Images, "images");
        var (markdown, html) = (Path.Combine(_root, "report.md"), Path.Combine(_root, "report.html"));
        var a = _report.AddSection("A");
        a.Write(Figure("Dose"));
        _ = MarkdownContentWriter.SaveWithImages(markdown, page => page.Write(_report), folder);
        HtmlContentWriter.Save(html, new HtmlPage("Study"), page => page.Write(_report));
        var old = Contents();

        a.Write(Figure("Weight"));
        a.Write(Failure());

        Assert.Throws<InvalidOperationException>(() => MarkdownContentWriter.SaveWithImages(markdown, page => page.Write(_report), folder));
        Assert.Throws<InvalidOperationException>(() => MarkdownContentWriter.Save(markdown, page => page.Write(_report), folder));
        Assert.Throws<InvalidOperationException>(() => HtmlContentWriter.Save(html, new HtmlPage("Study"), page => page.Write(_report)));
        Assert.Equal(["images/dose.svg", "report.html", "report.md"], old.Select(file => file.Name));
        Assert.Equal(old, Contents());
    }

    [Fact]
    public void ASecondDocumentWithFewerFiguresGivesOnlyItsOwnImages()
    {
        var path = Path.Combine(_root, "report.md");
        var folder = new ImageFolder(Images, "images");
        var first = MarkdownContentWriter.SaveWithImages(
            path,
            page =>
            {
                page.Write(Figure("Dose"));
                page.Write(Figure("Dose"));
                page.Write(new ImageBlock("Points fall.", ImageSource.Png(output => output.WriteByte(1))));
            },
            folder);
        Assert.Equal([Path.Combine(Images, "dose.svg"), Path.Combine(Images, "dose-2.svg"), Path.Combine(Images, "figure.png")], first);

        var second = MarkdownContentWriter.SaveWithImages(path, page => page.Write(Figure("Dose")), folder);
        Assert.Equal([Path.Combine(Images, "dose.svg")], second);
        Assert.Equal(4, Contents().Length);

        Assert.Empty(MarkdownContentWriter.SaveWithImages(path, page => page.WriteLine("No results."), folder));
    }

    [Fact]
    public void ADocumentThatGivesItsImagesHasTheFormOfCalloutThatTheCallerChose()
    {
        var path = Path.Combine(_root, "report.qmd");
        var folder = new ImageFolder(Images, "images");
        var a = _report.AddSection("A");
        a.WriteBlock(new CalloutBlock(CalloutKind.Warning, "Few rows."));
        a.Write(Figure("Dose"));

        var images = MarkdownContentWriter.SaveWithImages(path, page => page.Write(_report), folder, callouts: CalloutForm.Quarto);
        Assert.Equal([Path.Combine(Images, "dose.svg")], images);
        Assert.Equal(
            "# Study\n\n## A\n\n::: {.callout-warning}\nFew rows.\n:::\n\n**Dose**\n\n![Points rise.](images/dose.svg)\n", File.ReadAllText(path));

        _ = MarkdownContentWriter.SaveWithImages(path, page => page.Write(_report), folder);
        Assert.Contains("\n> **Warning:** Few rows.\n", File.ReadAllText(path), StringComparison.Ordinal);

        // A form that does not exist fails before the work, and keeps the old files.
        var old = Contents();
        Assert.Throws<ArgumentOutOfRangeException>("callouts", () => MarkdownContentWriter.SaveWithImages(
            path, _ => Assert.Fail("The work started."), folder, callouts: (CalloutForm)3));
        Assert.Equal(old, Contents());
    }

    /// <summary>A caller compares the paths with those in the directory, and deletes a file if they differ.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("/../images")]
    public void AnImagePathEqualsTheOneFromTheDirectory(string end)
    {
        foreach (var directory in new[] { Images + end, Path.GetRelativePath(Environment.CurrentDirectory, Images) + end })
        {
            var images = MarkdownContentWriter.SaveWithImages(
                Path.Combine(_root, "report.md"), page => page.Write(Figure("Dose")), new ImageFolder(directory, "images"));

            Assert.Equal(Directory.GetFiles(directory), images);
        }
    }

    [Fact]
    public void AMissingArgumentIsNamed()
    {
        Assert.Throws<ArgumentNullException>("title", () => new ContentReport(null!, _live));
        Assert.Throws<ArgumentNullException>("live", () => new ContentReport("Study", null!));
        Assert.Throws<ArgumentNullException>("heading", () => _report.AddSection(null!));
        var path = Path.Combine(_root, "report.md");
        Assert.Throws<ArgumentNullException>("images", () => MarkdownContentWriter.SaveWithImages(path, _ => Assert.Fail("The work started."), null!));
        Assert.Throws<ArgumentNullException>("write", () => MarkdownContentWriter.SaveWithImages(path, null!, new ImageFolder(Images, "images")));
    }

    private static ImageBlock Figure(string title) => new("Points rise.", ImageSource.Svg(output => output.Write("<svg/>"u8))) { Title = title };

    private static ImageBlock Failure() => new("Points fall.", ImageSource.Svg(_ => throw new InvalidOperationException())) { Title = "Failure" };

    /// <summary>Each file below the root, in order, with its text.</summary>
    private (string Name, string Text)[] Contents() =>
        [.. Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .Select(path => (Path.GetRelativePath(_root, path).Replace('\\', '/'), File.ReadAllText(path)))
            .OrderBy(file => file.Item1, StringComparer.Ordinal)];

    /// <summary>An output that fails once, at the first text that starts as the test says, and then works again.</summary>
    private sealed class FailingOutput : StringWriter
    {
        public FailingOutput()
            : base(CultureInfo.InvariantCulture) => NewLine = "\n";

        public string? FailsOnceAt { get; set; }

        public override void Write(string? value)
        {
            if (FailsOnceAt is { } start && value?.StartsWith(start, StringComparison.Ordinal) is true)
            {
                FailsOnceAt = null;
                throw new IOException();
            }

            base.Write(value);
        }
    }
}
