// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>Which calls write a string or a <see cref="RichText"/> as it is, and which ask the formatters about it.</summary>
public sealed class TextOrValueTests
{
    private static readonly ContentOptions s_none = new();

    private static readonly ContentOptions s_one = new()
    {
        Formatters = ContentFormatters.Empty
            .With<string>((_, _) => RichContent.Create(new ParagraphBlock("formatted")))
            .With<RichText>((_, _) => RichContent.Create(new ParagraphBlock("formatted"))),
    };

    private static readonly ContentOptions s_several = new()
    {
        Formatters = ContentFormatters.Empty
            .With<string>((_, _) => RichContent.Create(new HeadingBlock(1, "h"), new ParagraphBlock("p")))
            .With<RichText>((_, _) => RichContent.Create(new HeadingBlock(1, "h"), new ParagraphBlock("p"))),
    };

    /// <summary>Each call follows an open line that holds <c>a</c>.</summary>
    [Theory]
    [InlineData("none", "a x\n", "a x\n", "a x\n")]
    [InlineData("one", "a x\n", "a \n\nformatted\n", "a formatted\n")]
    [InlineData("several", "a x\n", "a \n\nh\n=\n\np\n", null)]
    public void OnlyAValueGoesToAFormatter(string formatters, string typed, string value, string? inLine)
    {
        var options = Options(formatters);
        var text = "x";
        RichText rich = "x";

        Assert.All<Action<ContentWriter>>(
            [page => page.Write(text), page => page.Write(rich), page => page.WriteLine(text), page => page.WriteLine(rich)],
            write => Assert.Equal(typed, AfterA(write)));
        Assert.All<Action<ContentWriter>>(
            [
                page => page.WriteValue(text),
                page => page.WriteValue(rich),
                page => page.Write((object)text),
                page => page.Write((object)rich),
                page => page.WriteLine((object)text),
                page => page.WriteLine((object)rich),
                page => WriteAny(page, text),
                page => WriteAny(page, rich),
                page => WriteAnyValue(page, text),
                page => WriteAnyValue(page, rich),
            ],
            write => Assert.Equal(value, AfterA(write)));
        Assert.All<Action<ContentWriter>>(
            [page => page.Write($"{text}"), page => page.Write($"{rich}"), page => page.WriteFormat($"{text}"), page => page.WriteFormat($"{rich}")],
            write =>
            {
                if (inLine is null)
                {
                    var error = Assert.Throws<ArgumentException>(() => AfterA(write));
                    Assert.Contains("Call WriteValue with the value instead.", error.Message, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Equal(inLine, AfterA(write));
                }
            });

        // Nothing is open before the value here.
        var alone = value["a ".Length..].TrimStart('\n');
        Assert.Equal(alone, TextContentWriter.Render(text, options));
        Assert.Equal(alone, TextContentWriter.Render(rich, options));

        string AfterA(Action<ContentWriter> write) => Written(options, page =>
        {
            page.Write("a ");
            write(page);
        });
    }

    [Theory]
    [InlineData("none")]
    [InlineData("one")]
    [InlineData("several")]
    public void ANullWritesNothingAndNoFormatterGetsIt(string formatters)
    {
        var options = Options(formatters);
        string? missing = null;
        RichText? missingRich = null;

        Assert.Equal("ab\n", Written(options, page =>
        {
            page.Write("a");
            page.Write(missing);
            page.WriteValue(missing);
            page.WriteValue(missingRich);
            page.Write((object?)missing);
            WriteAny(page, missing);
            page.Write($"{missing}{missingRich}");
            page.Write("b");
        }));
        Assert.Equal("", TextContentWriter.Render(missing, options));
        Assert.Equal("", TextContentWriter.Render(missingRich, options));
    }

    /// <summary>Two calls give what one call to <c>WriteLine</c> gives, whether the value joined the line or not.</summary>
    [Theory]
    [InlineData("none", "a x\nb\n")]
    [InlineData("one", "a \n\nformatted\n\nb\n")]
    [InlineData("several", "a \n\nh\n=\n\np\n\nb\n")]
    public void WriteLineEndsTheLineAfterAValue(string formatters, string expected)
    {
        foreach (var write in new Action<ContentWriter>[]
        {
            page => page.WriteLine((object)"x"),
            page =>
            {
                page.WriteValue("x");
                page.WriteLine();
            },
        })
        {
            Assert.Equal(expected, Written(Options(formatters), page =>
            {
                page.Write("a ");
                write(page);
                page.Write("b");
            }));
        }
    }

    /// <summary>The named method and the overload for an object agree in every format, and in a report's live view and document.</summary>
    [Theory]
    [InlineData("none")]
    [InlineData("one")]
    [InlineData("several")]
    public void WriteValueAgreesWithTheOverloadForAnObjectInEveryWriter(string formatters)
    {
        var options = Options(formatters);
        object?[] values =
        [
            null, "", "x", "x\ny\r\n", (RichText)"", RichText.Strong("x"), 'x', '\n', new[] { 'x' }, 1.5, new DateTime(2026, 12, 8), new object(),
            (FormattableString)$"a {1.5:F2}\nb {2}", RichContent.Empty, new HeadingBlock(1, "own"), new CodeBlock("x"),
            new DoseSummary("Aspirin", 1, 0, 2), TableBlock.Create(options, [1], new ContentColumn<int>("a", value => value)),
        ];
        Func<TextWriter, ContentWriter>[] writers =
        [
            output => new TextContentWriter(output, options),
            output => new ConsoleContentWriter(output, options),
            output => new MarkdownContentWriter(output, options),
            output => new HtmlContentWriter(output, options),
        ];

        foreach (var start in writers)
        {
            foreach (var value in values)
            {
                var expected = Both(start, page => page.Write(value));
                Assert.Contains("before", expected.Direct, StringComparison.Ordinal);
                Assert.Equal(expected, Both(start, page => page.WriteValue(value)));
            }
        }

        static (string Direct, string Live, string Document) Both(Func<TextWriter, ContentWriter> start, Action<ContentWriter> write)
        {
            var direct = WrittenBy(start, page => AroundText(page, write));
            ContentReport? report = null;
            var live = WrittenBy(start, page =>
            {
                report = new ContentReport("Study", page);
                AroundText(report.AddSection("A"), write);
                _ = report.ToContent(ContentOptions.Default); // This ends the open line.
            });

            // The values have described themselves, so the document has no formatters.
            return (direct, live, MarkdownContentWriter.Render(report));
        }

        static void AroundText(ContentWriter page, Action<ContentWriter> write)
        {
            page.WriteHeading(3, "Above");
            page.Write("before ");
            write(page);
            page.Write("after");
        }
    }

    [Fact]
    public void AReportSectionAsksTheFormattersOfTheLiveWriter()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using var live = new TextContentWriter(output, s_one);
        var report = new ContentReport("Study", live);
        var section = report.AddSection("A");
        section.WriteLine("x");
        section.WriteValue("x");

        Assert.Equal("Study\n=====\n\nA\n-\n\nx\n\nformatted\n", output.ToString());
        Assert.Equal("# Study\n\n## A\n\nx\n\nformatted\n", MarkdownContentWriter.Render(report));
    }

    [Fact]
    public void WriteBlockKeepsALevelAndAsksNoFormatterAndAValueNests()
    {
        var formats = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<HeadingBlock>((_, _) => RichContent.Create(new ParagraphBlock("formatted"))),
        };
        var heading = new HeadingBlock(2, "b");

        Assert.Equal("# a\n\n## b\n", Written(s_none, page => page.WriteBlock(heading)));
        Assert.Equal("# a\n\n### b\n", Written(s_none, page => page.WriteValue(heading)));
        Assert.Equal("# a\n\n### b\n", Written(s_none, page => page.Write(heading)));
        Assert.Equal("# a\n\n## b\n", Written(formats, page => page.WriteBlock(heading)));
        Assert.Equal("# a\n\nformatted\n", Written(formats, page => page.WriteValue(heading)));

        // Only a heading from WriteBlock or WriteHeading moves those of a later value.
        Assert.Equal("# a\n\n## b\n\n### c\n", Written(s_none, page =>
        {
            page.WriteBlock(heading);
            page.WriteValue(new HeadingBlock(1, "c"));
        }));
        Assert.Equal("# a\n\n### b\n\n## c\n", Written(s_none, page =>
        {
            page.WriteValue(heading);
            page.WriteValue(new HeadingBlock(1, "c"));
        }));

        static string Written(ContentOptions options, Action<ContentWriter> write) =>
            WrittenBy(output => new MarkdownContentWriter(output, options), page =>
            {
                page.WriteHeading(1, "a");
                write(page);
            });
    }

    /// <summary>C# converts the segment to a span, which has an overload of its own.</summary>
    [Fact]
    public void AnArraySegmentIsTextForWriteAndAValueForWriteValue()
    {
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<ArraySegment<char>>((_, _) => RichContent.Create(new ParagraphBlock("formatted"))),
        };
        var segment = new ArraySegment<char>(['a', 'b', 'c'], 1, 2);

        Assert.Equal("bc\n", Written(options, page => page.Write(segment)));
        Assert.Equal("formatted\n", Written(options, page => page.WriteValue(segment)));
        Assert.Equal("formatted\n", Written(options, page => page.Write((object)segment)));
    }

    [Fact]
    public void AFormattableStringKeepsItsStylesUnlessTheProviderReplacesIt()
    {
        FormattableString text = $"a {RichText.Strong("b")}";
        var replaces = new ContentOptions { FormatProvider = new CustomProvider((_, value) => value is FormattableString ? "replaced" : null) };
        var others = new ContentOptions { FormatProvider = new CustomProvider((_, _) => null) };

        Assert.Equal("a **b**\n", WrittenBy(output => new MarkdownContentWriter(output, others), page => page.WriteValue(text)));
        Assert.Equal("replaced\n", WrittenBy(output => new MarkdownContentWriter(output, replaces), page => page.WriteValue(text)));
    }

    [Fact]
    public void WriteValueThrowsAfterTheEndAlsoForANull()
    {
        using var output = new StringWriter();
        var page = new TextContentWriter(output);
        page.Dispose();

        Assert.Throws<ObjectDisposedException>(() => page.WriteValue("x"));
        Assert.Throws<ObjectDisposedException>(() => page.WriteValue(null));
    }

    private static ContentOptions Options(string formatters) => formatters switch
    {
        "none" => s_none,
        "one" => s_one,
        _ => s_several,
    };

    private static void WriteAny<T>(ContentWriter page, T value) => page.Write(value);

    private static void WriteAnyValue<T>(ContentWriter page, T value) => page.WriteValue(value);

    private static string Written(ContentOptions options, Action<ContentWriter> write) =>
        WrittenBy(output => new TextContentWriter(output, options), write);

    private static string WrittenBy(Func<TextWriter, ContentWriter> start, Action<ContentWriter> write)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var page = start(output))
        {
            write(page);
        }

        return output.ToString();
    }
}
