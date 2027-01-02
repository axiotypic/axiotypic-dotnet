// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;

namespace Axiotypic.Content.Tests;

/// <summary>How a value becomes content: formatters, its own content, then text.</summary>
public sealed class ContentOptionsTests
{
    [Fact]
    public void AFormatterCanAskForTheUsualContentOfItsValue()
    {
        var calls = 0;
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<DoseSummary>((summary, options) =>
            {
                calls++;
                return RichContent.Create(new HeadingBlock(1, "Study")).Add(options.GetContent(summary).Nest());
            }),
        };

        var text = TextContentWriter.Render(new DoseSummary("Aspirin", 1, 0, 2), options);

        Assert.Equal("Study\n=====\n\nAspirin\n-------\n\nMean 1.00, 90% interval 0.00 to 2.00.\n", text);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void TheLastFormatterComesFirstAndCanAskTheOneBeforeIt()
    {
        var formatters = ContentFormatters.Empty
            .With<object>((value, options) => Paragraph("first " + options.GetContent(value)))
            .With<int>((value, options) => Paragraph("second " + options.GetContent(value)));

        Assert.Equal("second first 1", Show(1));
        Assert.Equal("first a", Show("a"));

        string Show(object value) =>
            string.Join(' ', TextContentWriter.Render(value, new() { Formatters = formatters }).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                .Replace("\\n", "", StringComparison.Ordinal);
        static RichContent Paragraph(string text) => RichContent.Create(new ParagraphBlock(text));
    }

    [Fact]
    public void AFormatterComesBeforeTheContentOfAValueButAFormatInTheTextComesBeforeBoth()
    {
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<double>((_, _) => RichContent.Create(new ParagraphBlock("number"))),
        };

        Assert.Equal("number 1.50", options.Text($"{1.5} {1.5:F2}").ToString());
        Assert.Equal("number 1.50", options.Format($"{1.5} {1.5:F2}").ToString());
        Assert.Equal("number", TableBlock.Create(options, [1.5], new ContentColumn<double>("a", value => value)).Rows[0][0].ToString());
    }

    [Fact]
    public void AnOwnerDescribesItsValueOnlyIfNoFormatterDoes()
    {
        var (owned, other) = (new Uri("https://example.org/a"), new Uri("https://example.org/b"));
        Assert.Equal("owner", Describe(ContentFormatters.Empty));
        Assert.Equal("owner", Describe(ContentFormatters.Empty.With<double>((_, _) => Text("number"))));
        Assert.Equal("formatter", Describe(ContentFormatters.Empty.With<Uri>((_, _) => Text("formatter"))));
        Assert.Equal("formatter", Describe(ContentFormatters.Empty.With<object>((_, _) => Text("formatter"))));

        // A formatter that asks for the usual content gets the owner's, but only for the owner's value.
        Assert.Equal("owner", Describe(ContentFormatters.Empty.With<Uri>((value, inner) => inner.GetContent(value))));
        Assert.Equal("https://example.org/b", Describe(ContentFormatters.Empty.With<Uri>((_, inner) => inner.GetContent(other))));

        string Describe(ContentFormatters formatters) =>
            new ContentOptions { Formatters = formatters }.GetContent(owned, inner =>
            {
                // The owner can ask for the value's own content without an endless loop.
                Assert.Equal("https://example.org/a\n", TextContentWriter.Render(inner.GetContent(owned)));
                return Text("owner");
            }).ToString().TrimEnd('\n');

        static RichContent Text(string text) => RichContent.Create(new ParagraphBlock(text));
    }

    [Fact]
    public void AFormatterMustGiveContent() =>
        Assert.Throws<InvalidOperationException>(() =>
            new ContentOptions { Formatters = ContentFormatters.Empty.With<int>((_, _) => null!) }.GetContent(1));

    [Fact]
    public void EachKindOfValueGivesItsContent()
    {
        var options = ContentOptions.Default;
        var block = new CodeBlock("a");
        var content = RichContent.Create(block);

        Assert.Empty(options.GetContent(null).Blocks);
        Assert.Same(content, options.GetContent(content));
        Assert.Same(block, Assert.Single(options.GetContent(block).Blocks));
        Assert.Equal(2, options.GetContent(new DoseSummary("a", 1, 2, 3)).Blocks.Length);
        Assert.Equal(["a", "", "b"], Lines("a\n\nb"));
        Assert.Equal(["1.5"], Lines(1.5));
        Assert.Equal(["(1, 2)"], Lines((1, 2)));
        Assert.Equal("a  b\nc  d", Assert.IsType<CodeBlock>(Assert.Single(options.GetContent(new Columns()).Blocks)).Text);
        Assert.Equal([RunStyle.Strong], options.GetContent(RichText.Strong("a")).Blocks.OfType<ParagraphBlock>().Single().Lines[0].Runs.Select(run => run.Style));

        IEnumerable<string> Lines(object value) =>
            Assert.IsType<ParagraphBlock>(Assert.Single(options.GetContent(value).Blocks)).Lines.Select(line => line.ToString());
    }

    [Fact]
    public void TextKeepsTheStyleOfItsParts()
    {
        var options = ContentOptions.Default;
        TextRun[] expected = [new("a "), new("b", RunStyle.Strong), new(" {1.50}")];

        Assert.Equal(expected, options.Text($"a {RichText.Strong("b")} {{{1.5:F2}}}").Runs);
        Assert.Equal(expected, options.Format($"a {RichText.Strong("b")} {{{1.5:F2}}}").Runs);
    }

    [Theory]
    [InlineData("{0,6}|{1,-6}|{0,1}|{1,4:F1}", "   abc|1.26  |abc| 1.3")]
    [InlineData("{1:0.0}{0}", "1.3abc")]
    [InlineData("{0 , -5 }|{1 , 5 :F1}", "abc  |  1.3")]
    [InlineData("{{0}}", "{0}")]
    [InlineData("", "")]
    public void ACompositeFormatGivesTheSameTextAsDotNet(string format, string expected)
    {
        object[] arguments = ["abc", 1.26];

        Assert.Equal(expected, string.Format(CultureInfo.InvariantCulture, format, arguments));
        Assert.Equal(expected, ContentOptions.Default.Format(System.Runtime.CompilerServices.FormattableStringFactory.Create(format, arguments)).ToString());
    }

    [Theory]
    [InlineData("{")]
    [InlineData("}")]
    [InlineData("{0")]
    [InlineData("{}")]
    [InlineData("{1}")]
    [InlineData("{-1}")]
    [InlineData("{0,a}")]
    [InlineData("{0,+3}")]
    [InlineData("{0,\t3}")]
    [InlineData("{0:bad{format}")]
    [InlineData("{0,-2147483648}")]
    [InlineData("{0,10000000}")]
    [InlineData("{0\0}")]
    public void AnInvalidCompositeFormatIsRefused(string format) =>
        Assert.Throws<FormatException>(() =>
            ContentOptions.Default.Format(System.Runtime.CompilerServices.FormattableStringFactory.Create(format, "a")));

    [Fact]
    public void DatesUseTheIsoFormInTheInvariantCulture()
    {
        var date = new DateTime(2026, 12, 8);
        Assert.Equal("2026-12-08", Show(date));
        Assert.Equal("2026-12-08 09:00:00", Show(date.AddHours(9)));
        Assert.Equal("2026-12-08 09:00:00.25", Show(date.AddHours(9).AddMilliseconds(250)));
        Assert.Equal("2026-12-08", Show(new DateOnly(2026, 12, 8)));
        Assert.Equal("09:00:00", Show(new TimeOnly(9, 0)));
        Assert.Equal("2026-12-08 00:00:00 +01:00", Show(new DateTimeOffset(date, TimeSpan.FromHours(1))));
        Assert.Equal("12/2026", ContentOptions.Default.Text($"{date:MM/yyyy}").ToString());

        static string Show(object value) => InCulture.Run("de-DE", () => ContentOptions.Default.Text($"{value}").ToString());
    }

    [Fact]
    public void AProviderWithOnlyNumbersNeverUsesTheCultureOfTheMachine()
    {
        var numbers = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("fr-FR").NumberFormat };
        var dates = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE").DateTimeFormat };
        var date = new DateTime(2026, 12, 8);

        Assert.Equal("1,5 2026-12-08 December", InCulture.Run("de-DE", () => numbers.Text($"{1.5} {date} {date:MMMM}").ToString()));
        Assert.Equal("1.5 08.12.2026", InCulture.Run("fr-FR", () => dates.Text($"{1.5} {date}").ToString()));
    }

    [Fact]
    public void TheLimitsAreAtLeast1()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ContentOptions { MaxRows = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ContentOptions { MaxDigits = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ContentOptions { MaxColumns = 0 });
        Assert.Equal((20, 6), (ContentOptions.Default.MaxRows, ContentOptions.Default.MaxDigits));
        Assert.Equal(100, ContentOptions.Default.MaxColumns);
        Assert.Null(new ContentOptions { MaxRows = null }.MaxRows);
        Assert.Null(new ContentOptions { MaxColumns = null }.MaxColumns);
    }

    [Fact]
    public void TheCopyWithoutLimitsKeepsTheRestAndLeavesTheOriginalAlone()
    {
        var provider = CultureInfo.GetCultureInfo("de-DE");
        var formatters = ContentFormatters.Empty.With<bool>((value, _) => RichContent.Create(new ParagraphBlock(value ? "yes" : "no")));
        var options = new ContentOptions { FormatProvider = provider, Formatters = formatters, MaxRows = 3, MaxColumns = 4, MaxDigits = 5 };

        var complete = options.WithoutLimits();

        Assert.Equal((null, null, null), (complete.MaxRows, complete.MaxColumns, complete.MaxDigits));
        Assert.Same(provider, complete.FormatProvider);
        Assert.Same(formatters, complete.Formatters);
        Assert.Equal((3, 4, 5), (options.MaxRows, options.MaxColumns, options.MaxDigits));
        Assert.Equal(complete, complete.WithoutLimits());

        _ = ContentOptions.Default.WithoutLimits();
        Assert.Equal((20, 100, 6), (ContentOptions.Default.MaxRows, ContentOptions.Default.MaxColumns, ContentOptions.Default.MaxDigits));
    }

    [Fact]
    public void TheFormatOfAColumnStillDecidesItsDigitsWithoutLimits()
    {
        var table = TableBlock.Create(
            ContentOptions.Default.WithoutLimits(), [0.123456789], new("format", value => value) { Format = "F2" }, new("none", value => value));

        Assert.Equal(["0.12", "0.123456789"], table.Rows[0].Select(cell => cell.ToString()));
    }

    // The package check compiles such a program and expects the build to fail. This finds a lost message sooner.
    [Fact]
    public void ANumberInABlockIsAnErrorThatNamesOptionsText()
    {
        var method = typeof(BlockTextHandler).GetMethods().Single(method => method.IsGenericMethod);
        var obsolete = method.GetCustomAttribute<ObsoleteAttribute>();

        Assert.NotNull(obsolete);
        Assert.True(obsolete.IsError);
        Assert.Contains("options.Text", obsolete.Message, StringComparison.Ordinal);
    }

    private sealed class Columns
    {
        public override string ToString() => "a  b\r\nc  d\r\n".ReplaceLineEndings("\n");
    }
}
