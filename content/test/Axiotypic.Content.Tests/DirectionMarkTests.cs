// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text;

namespace Axiotypic.Content.Tests;

/// <summary>
/// Some cultures put an invisible mark in a number or a date, which keeps a sign or a separator in its place. It must stay there.
/// The same mark in text from somebody else must show as an escape.
/// </summary>
public class DirectionMarkTests
{
    private static readonly object[] s_values =
    [
        -1234567.5, 1E-300, -5m, -7, -0.25f, new DateTime(2026, 12, 8, 9, 5, 0), new DateOnly(2026, 12, 8), new TimeOnly(9, 5),
        new DateTimeOffset(2026, 12, 8, 9, 5, 0, TimeSpan.FromHours(-3)), new System.Numerics.Complex(-1, -2),
    ];

    [Fact]
    public void ANumberOrADateIsTheSameAsInDotNetInEveryCulture()
    {
        var withMark = 0;
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.AllCultures).Where(culture => culture.Name.Length > 0))
        {
            var options = new ContentOptions { FormatProvider = culture };
            foreach (var value in s_values)
            {
                var expected = ((IFormattable)value).ToString(null, culture);
                withMark += expected.AsSpan().ContainsAny("\u061C\u200E\u200F") ? 1 : 0;

                Assert.Equal($"a {expected}\n", TextContentWriter.Render(options.Text($"a {value}"), options));
                Assert.Equal($"<p>a {expected}</p>\n", WebUtility.HtmlDecode(HtmlContentWriter.Render(options.Text($"a {value}"), options)));
                var read = MarkdownReader.Text(Assert.Single(MarkdownReader.Blocks(MarkdownContentWriter.Render(options.Text($"a {value}"), options))));
                Assert.Equal($"a {expected}", read.ToString());
            }
        }

        Assert.True(withMark > 100, $"Only {withMark} values had a mark, so this test shows little.");
    }

    [Fact]
    public void ANegativeNumberInHebrewKeepsItsMarkWhereverItIs()
    {
        var hebrew = CultureInfo.GetCultureInfo("he-IL");
        var options = new ContentOptions { FormatProvider = hebrew };
        var number = (-1.5).ToString(hebrew);
        Assert.Equal("\u200E-1.5", number);

        using var output = new StringWriter { NewLine = "\n" };
        using (var writer = new TextContentWriter(output, options))
        {
            writer.WriteLine($"{-1.5} and {-1.5,8:F1}|");
            writer.WriteFormat($"{-1.5}");
            writer.Write(-1.5);
            writer.Write(TableBlock.Create(options, [-1.5, 22.25], new ContentColumn<double>("x", value => value), new("n", value => (int)value)));
        }

        Assert.Equal(
            $"{number} and    {number}|\n{number}{number}\n\n    x   n\n-----  --\n {number}  \u200E-1\n22.25  22\n",
            output.ToString());
    }

    [Fact]
    public void AStyledNumberKeepsItsMarkAtATerminal()
    {
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("he-IL") };
        using var output = new StringWriter { NewLine = "\n" };
        using (var writer = new ConsoleContentWriter(output, options) { Terminal = new() { Width = 40, UsesEscapes = true } })
        {
            writer.WriteHeading(2, $"At {-1.5}\u200E");
        }

        Assert.Contains("At \u200E-1.5\\u200E", output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\u200E-1.5", @"\u200E-1.5")]
    [InlineData("10\u200F/12", @"10\u200F/12")]
    [InlineData("\u061C", @"\u061C")]
    public void AMarkInTextShowsAsAnEscapeEvenNextToANumber(string text, string shown)
    {
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("he-IL") };
        var content = options.Text($"{text}{-2}{text}");

        Assert.Equal($"{shown}\u200E-2{shown}\n", TextContentWriter.Render(content, options));
        Assert.Equal($"<p>{shown}\u200E-2{shown}</p>\n", HtmlContentWriter.Render(content, options));
        Assert.Equal($"{shown}\n", TextContentWriter.Render(new Reading(text), options));
    }

    [Fact]
    public void ACharacterThatReversesTextIsAnEscapeEvenInANumber() =>
        Assert.Equal("\\u202E5\n", TextContentWriter.Render(ContentOptions.Default.Text($"{5:\u202E0}")));

    [Fact]
    public void NewTextInARunDoesNotKeepThePlacesOfTheOldMarks()
    {
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("he-IL") };
        var run = Assert.Single(options.Text($"{-1.5}").Runs);

        Assert.Equal("\\u200Ex\n", TextContentWriter.Render(RichText.FromRuns(run with { Text = "\u200Ex" })));
        Assert.Equal("\u200E-1.5\n", TextContentWriter.Render(RichText.FromRuns(run with { Style = RunStyle.Strong })));
        Assert.Equal(new TextRun("\u200E-1.5"), run);
        Assert.Equal(new TextRun("\u200E-1.5").GetHashCode(), run.GetHashCode());
    }

    [Theory]
    [InlineData(1255, "\u200E-1.5")]
    [InlineData(1252, "-1.5")]
    [InlineData(437, "-1.5")]
    [InlineData(20127, "-1.5")]
    public void AnEncodingThatLacksTheMarkLeavesItOut(int codePage, string expected)
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("he-IL") };
        using var bytes = new MemoryStream();
        using (var writer = new TextContentWriter(new StreamWriter(bytes, encoding) { NewLine = "\n" }, options) { CloseOutput = true })
        {
            writer.Write(-1.5);
        }

        Assert.Equal(expected + "\n", encoding.GetString(bytes.ToArray()));
    }

    [Fact]
    public void AnHtmlPageThatIsNotUnicodeHasAReferenceForTheMark()
    {
        using var bytes = new MemoryStream();
        using (var writer = new HtmlContentWriter(
            new StreamWriter(bytes, Encoding.ASCII) { NewLine = "\n" },
            new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("he-IL") })
        { CloseOutput = true })
        {
            writer.Write(-1.5);
        }

        Assert.Equal("<p>&#x200E;-1.5</p>\n", Encoding.ASCII.GetString(bytes.ToArray()));
    }

    /// <summary>A type of a caller that has a format. Its text can come from anywhere.</summary>
    private sealed class Reading(string text) : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider) => text;
    }
}
