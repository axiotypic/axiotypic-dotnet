// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>Which interpolated strings keep their styles and the culture of the options, and which C# makes into a string first.</summary>
public sealed class InterpolationTests
{
    private const double Number = 1234.5678;
    private static readonly RichText s_total = RichText.Strong("Total");
    private static readonly RichText s_link = RichText.Link("protocol", new Uri("https://example.com/a"));

    [Theory]
    [InlineData("de-DE", "en-US", ".")]
    [InlineData("en-US", "de-DE", ",")]
    public void EachCallThatTakesTheValuesKeepsStylesLinksDigitsAndEscaping(string machine, string writer, string separator)
    {
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo(writer) };
        var name = "<b> & *x*";
        var markdown = $@"**Total** of \<b> & \*x\* in the [protocol](https://example.com/a): 1234{separator}57 and 0{separator}30000000000000004";
        var html = $"<strong>Total</strong> of &lt;b&gt; &amp; *x* in the <a href=\"https://example.com/a\">protocol</a>: 1234{separator}57 and 0{separator}30000000000000004";

        InCulture.Run(machine, () =>
        {
            Action<ContentWriter>[] lines =
            [
                page => page.Write($"{s_total} of {name} in the {s_link}: {Number:F2} and {0.1 + 0.2}"),
                page => page.WriteLine($"{s_total} of {name} in the {s_link}: {Number:F2} and {0.1 + 0.2}"),
                page => page.WriteFormat($"{s_total} of {name} in the {s_link}: {Number:F2} and {0.1 + 0.2}"),
                page => page.WriteLineFormat($"{s_total} of {name} in the {s_link}: {Number:F2} and {0.1 + 0.2}"),
            ];
            Action<ContentWriter>[] headings =
            [
                page => page.WriteHeading(2, $"{s_total} of {name} in the {s_link}: {Number:F2} and {0.1 + 0.2}"),
                page => page.WriteHeadingFormat(2, $"{s_total} of {name} in the {s_link}: {Number:F2} and {0.1 + 0.2}"),
            ];
            RichText[] texts =
            [
                options.Text($"{s_total} of {name} in the {s_link}: {Number:F2} and {0.1 + 0.2}"),
                options.Format($"{s_total} of {name} in the {s_link}: {Number:F2} and {0.1 + 0.2}"),
            ];

            Assert.All(lines, write => Assert.Equal($"{markdown}\n", Markdown(write, options)));
            Assert.All(lines, write => Assert.Equal($"<p>{html}</p>\n", Html(write, options)));
            Assert.All(headings, write => Assert.Equal($"## {markdown}\n", Markdown(write, options)));
            Assert.All(headings, write => Assert.Equal($"<h2>{html}</h2>\n", Html(write, options)));
            Assert.All(texts, text => Assert.Equal($"{markdown}\n", MarkdownContentWriter.Render(text, options)));
            Assert.All(texts, text => Assert.Equal($"<p>{html}</p>\n", HtmlContentWriter.Render(text, options)));
            return true;
        });
    }

    /// <summary>The compiler gives no error for any of these. The documentation of each method says so.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStringThatTheCompilerMakesFirstHasNoStylesAndTheCultureOfTheMachine(bool known) => InCulture.Run("de-DE", () =>
    {
        var options = ContentOptions.Default;
        var made = $"{s_total} {Number:F2}";
        const string Lost = "Total 1234,57";

        Assert.Equal($"{Lost}\n", MarkdownContentWriter.Render($"{s_total} {Number:F2}", options));
        Assert.Equal($"<p>{Lost}</p>\n", HtmlContentWriter.Render($"{s_total} {Number:F2}", options));
        Assert.Equal($"{Lost}\n", TextContentWriter.Render($"{s_total} {Number:F2}", options));

        Assert.Equal($"{Lost}\n", Markdown(page => page.Write(made)));
        Assert.Equal($"# {Lost}\n", Markdown(page => page.WriteHeading(1, made)));
        Assert.Equal(Lost, options.Text(made).ToString());
        Assert.Equal($"{Lost} mg\n", Markdown(page => page.Write($"{s_total} {Number:F2}" + " mg")));
        Assert.Equal($"# {Lost} mg\n", Markdown(page => page.WriteHeading(1, $"{s_total} {Number:F2}" + " mg")));

        // Both branches are interpolated strings in the first call, and it makes no difference.
        Assert.Equal(known ? $"{Lost}\n" : "none\n", Markdown(page => page.Write(known ? $"{s_total} {Number:F2}" : $"none")));
        Assert.Equal(known ? $"# {Lost}\n" : "# none\n", Markdown(page => page.WriteHeading(1, known ? $"{s_total} {Number:F2}" : "none")));
        return true;
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextFromTheOptionsCanBeChosenOrJoined(bool known) => InCulture.Run("de-DE", () =>
    {
        var options = ContentOptions.Default;
        const string Kept = "**Total** 1234.57";

        Assert.Equal(known ? $"# {Kept}\n" : "# none\n", Markdown(page => page.WriteHeading(1, known ? options.Text($"{s_total} {Number:F2}") : "none")));
        Assert.Equal($"{Kept} mg\n", Markdown(page => page.Write(options.Text($"{s_total} {Number:F2}") + " mg")));

        // C# reads two interpolated strings with a plus sign between them as one.
        Assert.Equal($"{Kept}\n", Markdown(page => page.Write($"{s_total} " + $"{Number:F2}")));
        Assert.Equal($"# {Kept}\n", Markdown(page => page.WriteHeading(1, $"{s_total} " + $"{Number:F2}")));
        Assert.Equal($"{Kept}\n", MarkdownContentWriter.Render(options.Text($"{s_total} " + $"{Number:F2}"), options));

        FormattableString later = $"{s_total} {Number:F2}";
        Assert.Equal($"# {Kept}\n", Markdown(page => page.WriteHeadingFormat(1, later)));
        return true;
    });

    [Fact]
    public void AHeadingFromAFormatIsAHeadingLikeAnyOther()
    {
        Assert.Equal(
            "## Dose 1.5\n\n### Aspirin\n\nMean 12.35, 90% interval 10.00 to 14.50.\n",
            Markdown(page =>
            {
                page.WriteHeadingFormat(2, $"Dose {1.5}");
                page.Write(new DoseSummary("Aspirin", 12.345, 10, 14.5));
            }));

        using var page = new TextContentWriter(TextWriter.Null);
        Assert.Throws<ArgumentNullException>("text", () => page.WriteHeadingFormat(1, null!));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => page.WriteHeadingFormat(0, $"a"));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => page.WriteHeadingFormat(7, $"a"));
    }

    /// <summary>A formatter and <c>ToString</c> are the caller's code, which must not run for a document that has ended.</summary>
    [Fact]
    public void AWriterThatHasEndedRefusesAFormatWithoutReadingItsValues()
    {
        var calls = 0;
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<Version>((_, _) =>
            {
                calls++;
                throw new InvalidOperationException("The value was read.");
            }),
        };
        var page = new TextContentWriter(TextWriter.Null, options);
        page.Dispose();
        FormattableString text = $"{new Version(1, 2)}";

        Assert.Throws<ObjectDisposedException>(() => page.WriteFormat(text));
        Assert.Throws<ObjectDisposedException>(() => page.WriteLineFormat(text));
        Assert.Throws<ObjectDisposedException>(() => page.WriteHeadingFormat(1, text));
        Assert.Equal(0, calls);
    }

    private static string Markdown(Action<ContentWriter> write, ContentOptions? options = null) =>
        Written(output => new MarkdownContentWriter(output, options), write);

    private static string Html(Action<ContentWriter> write, ContentOptions? options = null) =>
        Written(output => new HtmlContentWriter(output, options), write);

    private static string Written(Func<TextWriter, ContentWriter> start, Action<ContentWriter> write)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var page = start(output))
        {
            write(page);
        }

        return output.ToString();
    }
}
