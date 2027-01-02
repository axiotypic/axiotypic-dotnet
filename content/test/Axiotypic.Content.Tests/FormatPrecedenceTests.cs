// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Tests;

/// <summary>Which of a format, a formatter and the provider decides the text of a value, in each place that takes one.</summary>
public sealed class FormatPrecedenceTests
{
    private const double Number = 1234.56789;

    private static readonly ContentFormatters s_formatters = ContentFormatters.Empty
        .With<double>((number, inner) => Paragraph(inner.Text($"<{number:F1}>")));

    /// <summary>The columns are a value alone, a value with a format in a line, and a cell without and with a format.</summary>
    [Theory]
    [InlineData("invariant", false, "1234.56789", "1234.57", "1234.57", "1234.57")]
    [InlineData("numbers", false, "1234,56789", "1234,57", "1234,57", "1234,57")]
    [InlineData("custom", false, "custom", "custom F2", "custom", "custom F2")]
    [InlineData("invariant", true, "<1234.6>", "1234.57", "<1234.6>", "1234.57")]
    [InlineData("numbers", true, "<1234,6>", "1234,57", "<1234,6>", "1234,57")]
    [InlineData("custom", true, "<custom F1>", "custom F2", "<custom F1>", "custom F2")]
    public void AFormatComesBeforeAFormatterAndTheProviderAppliesToBoth(
        string provider, bool hasFormatter, string alone, string formatted, string cell, string formattedCell)
    {
        var options = new ContentOptions
        {
            FormatProvider = provider switch
            {
                "numbers" => CultureInfo.GetCultureInfo("de-DE").NumberFormat,
                "custom" => new CustomProvider((format, _) => $"custom {format}".TrimEnd()),
                _ => CultureInfo.InvariantCulture,
            },
            Formatters = hasFormatter ? s_formatters : ContentFormatters.Empty,
        };

        // The machine has another culture, so a fallback to it would show.
        InCulture.Run("fr-FR", () =>
        {
            Assert.Equal($"{alone}\n", TextContentWriter.Render(Number, options));
            Assert.Equal($"{alone}\n", Written(page => page.Write(Number)));
            Assert.Equal(alone, Line(options.GetContent(Number)));

            Assert.Equal($"{alone} {formatted}", options.Text($"{Number} {Number:F2}").ToString());
            Assert.Equal($"{alone} {formatted}", options.Format($"{Number} {Number:F2}").ToString());
            Assert.Equal($"{alone} {formatted}\n", Written(page => page.Write($"{Number} {Number:F2}")));
            Assert.Equal($"{alone} {formatted}\n", Written(page => page.WriteFormat($"{Number} {Number:F2}")));

            Assert.Equal(cell, Cell(null).Rows[0][0].ToString());
            Assert.Equal(cell, Cell("").Rows[0][0].ToString());
            Assert.Equal(formattedCell, Cell("F2").Rows[0][0].ToString());

            // Only the table's own rounding has a note.
            Assert.Equal(hasFormatter || provider is "custom" ? null : 6, Cell(null).RoundedDigits);
            Assert.Null(Cell("F2").RoundedDigits);
            return 0;
        });

        TableBlock Cell(string? format) =>
            TableBlock.Create(options, [Number], new ContentColumn<double>("a", value => value) { Format = format });

        string Written(Action<ContentWriter> write) => WrittenWith(options, write);
    }

    [Fact]
    public void AWidthAloneIsNotAFormat() =>
        Assert.Equal(
            "  <1234.6>|<1234.6>  | 1234.57",
            new ContentOptions { Formatters = s_formatters }.Text($"{Number,10}|{Number,-10}|{Number,8:F2}").ToString());

    [Fact]
    public void AValueThatCannotUseAFormatStillGoesToItsFormatter()
    {
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<bool>((value, _) => Paragraph(value ? "yes" : "no")),
        };

        Assert.Equal("yes", options.Text($"{true:F2}").ToString());
        Assert.Equal("yes", options.Format($"{true:F2}").ToString());
        Assert.Equal("yes", TableBlock.Create(options, [true], new ContentColumn<bool>("a", value => value) { Format = "F2" }).Rows[0][0].ToString());
    }

    /// <summary>The overloads for a string and for <see cref="RichText"/> add the text as it is.</summary>
    [Fact]
    public void OnlyTheOverloadForAnObjectSendsTextToAFormatter()
    {
        var options = new ContentOptions { Formatters = ContentFormatters.Empty.With<object>((_, _) => Paragraph("replacement")) };
        var text = "sample";
        var rich = RichText.Strong("sample");

        Assert.Equal("sample\n", Written(page => page.Write(text)));
        Assert.Equal("sample\n", Written(page => page.WriteLine(text)));
        Assert.Equal("sample\n", Written(page => page.Write(rich)));
        Assert.Equal("sample\n", Written(page => page.WriteLine(rich)));
        Assert.Equal("replacement\n", Written(page => page.Write((object)text)));
        Assert.Equal("replacement\n", Written(page => page.WriteLine((object)text)));
        Assert.Equal("replacement\n", Written(page => page.Write((object)rich)));
        Assert.Equal("replacement\n", Written(page => page.WriteLine((object)rich)));

        Assert.Equal("replacement", Line(options.GetContent(text)));
        Assert.Equal("replacement replacement", options.Text($"{text} {rich}").ToString());
        Assert.Equal("replacement", TableBlock.Create(options, [text], new ContentColumn<string>("a", value => value)).Rows[0][0].ToString());

        string Written(Action<ContentWriter> write) => WrittenWith(options, write);
    }

    [Fact]
    public void AFormatterForAFormattableStringComesBeforeItsOwnText()
    {
        FormattableString text = $"{RichText.Strong("dose")} {1.5:F2}";
        var replaces = new ContentOptions { Formatters = ContentFormatters.Empty.With<FormattableString>((_, _) => Paragraph("replacement")) };
        var adds = new ContentOptions { Formatters = ContentFormatters.Empty.With<FormattableString>((value, inner) => inner.GetContent(value).Add(new ParagraphBlock("note"))) };

        Assert.Equal("replacement", Line(replaces.GetContent(text)));
        Assert.Equal("replacement\n", HtmlContentWriter.Render(text, replaces).Replace("<p>", "", StringComparison.Ordinal).Replace("</p>", "", StringComparison.Ordinal));
        Assert.Equal("replacement\n", WrittenWith(replaces, page => page.Write(text)));
        Assert.Equal("replacement\n", WrittenWith(replaces, page => page.WriteLine(text)));
        Assert.Equal("a replacement\n", WrittenWith(replaces, page => page.Write($"a {text}")));

        // The usual content that a formatter asks for has the styles too.
        Assert.Equal("**dose** 1.50\n\nnote\n", MarkdownContentWriter.Render(text, adds));

        // These take the text itself and not a value. A value inside it follows the usual order, where a format comes first.
        Assert.Equal("dose 1.50", replaces.Format(text).ToString());
        Assert.Equal("replacement", replaces.Format($"{text}").ToString());
        Assert.Equal("dose 1.50", replaces.Format($"{text:x}").ToString());
        Assert.Equal("dose 1.50", replaces.Text($"{text:x}").ToString());
        Assert.Equal("dose 1.50\n", WrittenWith(replaces, page => page.WriteFormat(text)));
    }

    [Fact]
    public void AFormatComesBeforeTheContentOfAValueThatHasBoth()
    {
        Assert.Equal("content text F2", ContentOptions.Default.Text($"{new Both()} {new Both():F2}").ToString());
        Assert.Equal("content text F2", ContentOptions.Default.Format($"{new Both()} {new Both():F2}").ToString());
    }

    [Fact]
    public void TheLastFormatterWinsEvenIfAnEarlierOneHasAMoreSpecificType()
    {
        var calls = new List<string>();
        var specific = ContentFormatters.Empty.With<double>((number, inner) =>
        {
            calls.Add("double");
            return inner.GetContent(number);
        });
        var both = specific.With<object>((value, inner) =>
        {
            calls.Add("object");
            return inner.GetContent(value);
        });

        // Each formatter asks for the usual content of the same value, and none gets it twice.
        Assert.Equal("1.5", Line(new ContentOptions { Formatters = both }.GetContent(1.5)));
        Assert.Equal(["object", "double"], calls);

        calls.Clear();
        Assert.Equal("1.5", Line(new ContentOptions { Formatters = specific }.GetContent(1.5)));
        Assert.Equal(["double"], calls);
    }

    private static string WrittenWith(ContentOptions options, Action<ContentWriter> write)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var page = new TextContentWriter(output, options))
        {
            write(page);
        }

        return output.ToString();
    }

    private static RichContent Paragraph(RichText text) => RichContent.Create(new ParagraphBlock(text));

    private static string Line(RichContent content) =>
        Assert.Single(Assert.IsType<ParagraphBlock>(Assert.Single(content.Blocks)).Lines).ToString();

    private sealed class Both : IFormattable, IContentSource
    {
        public RichContent ToContent(ContentOptions options) => Paragraph("content");

        public string ToString(string? format, IFormatProvider? formatProvider) => $"text {format}";
    }
}
