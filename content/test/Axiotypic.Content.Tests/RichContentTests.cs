// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>What content keeps from the options that made it, and what each writer still decides.</summary>
public sealed class RichContentTests
{
    private static readonly ContentOptions s_german = new() { FormatProvider = CultureInfo.GetCultureInfo("de-DE"), MaxColumns = 2 };
    private static readonly ContentOptions s_american = s_german with { FormatProvider = CultureInfo.GetCultureInfo("en-US") };

    [Fact]
    public void TheObsoleteNameForTheFallbackOfARawBlockGivesTheSameContent()
    {
        var other = RichContent.Create(new ParagraphBlock("other"));
        var raw = new RawBlock("text/html", "<hr>", other);

        Assert.Same(other, raw.Fallback);
#pragma warning disable CS0618 // This checks the obsolete name.
        Assert.Same(other, raw.Otherwise);
#pragma warning restore CS0618
    }

    [Fact]
    public void ContentKeepsItsNumbersAndTheWriterLimitsTheColumns()
    {
        var content = RichContent.Create(new TableBlock(
            TableBlock.Create(s_german, [1], new("First", _ => 1.5), new("Middle", _ => 2), new("Last", _ => 3)))
        {
            CanDropColumns = true,
        });

        Assert.Equal(
            "First  ...  Last\n-----  ---  ----\n  1,5  ...     3\n\n1 of 3 columns is not shown.\n",
            TextContentWriter.Render(content, s_american));
        const string All = "First  Middle  Last\n-----  ------  ----\n  1,5       2     3\n";
        Assert.Equal(All, content.ToString());
        Assert.Equal(All, content.Blocks[0].ToString());
    }

    [Fact]
    public void TheCountsThatAWriterAddsAreInItsOwnCulture()
    {
        var content = RichContent.Create(new TableBlock(TableBlock.Create(s_german, [1234.5], new ContentColumn<double>("a", value => value) { Format = "N1" }))
        {
            OmittedRows = new OmittedRows(1, 2980),
        });

        Assert.Equal("a\n-------\n1.234,5\n(2.980 rows not shown)\n", WithoutPadding(TextContentWriter.Render(content, s_german)));
        Assert.Equal("a\n-------\n1.234,5\n(2,980 rows not shown)\n", WithoutPadding(TextContentWriter.Render(content, s_american)));
        Assert.Equal("a\n-------\n1.234,5\n(2,980 rows not shown)\n", WithoutPadding(InCulture.Run("de-DE", content.ToString)));

        static string WithoutPadding(string text) => string.Concat(text.TrimEnd('\n').Split('\n').Select(line => line.Trim() + "\n"));
    }

    [Fact]
    public void AFormatterOfTheWriterSeesTheContentButNotItsValues()
    {
        var content = ContentOptions.Default.GetContent(1.5);

        Assert.Equal("1.5\n", TextContentWriter.Render(content, With<double>()));
        Assert.Equal("1.5\n\nnote\n", TextContentWriter.Render(content, With<RichContent>()));

        var options = With<object>();
        content = options.GetContent(1.5);
        Assert.Equal("1.5\n\nnote\n\nnote\n", TextContentWriter.Render(content, options));
        Assert.Equal("1.5\n\nnote\n", TextContentWriter.Render(content, options with { Formatters = ContentFormatters.Empty }));

        static ContentOptions With<T>()
            where T : notnull => new()
            {
                Formatters = ContentFormatters.Empty.With<T>((value, inner) => inner.GetContent(value).Add(new ParagraphBlock("note"))),
            };
    }

    [Fact]
    public void EachWriterMakesAnImageAgain()
    {
        var drawing = "<svg>1</svg>"u8.ToArray();
        var content = RichContent.Create(new ImageBlock("a", ImageSource.Svg(image => image.Write(drawing))));
        var before = HtmlContentWriter.Render(content);

        drawing = "<svg>2</svg>"u8.ToArray();

        Assert.NotEqual(before, HtmlContentWriter.Render(content));
    }
}
