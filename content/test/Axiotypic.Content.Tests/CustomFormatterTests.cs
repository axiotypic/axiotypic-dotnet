// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Content.Tests;

/// <summary>What an <see cref="ICustomFormatter"/> in the provider can change, and what it cannot.</summary>
public sealed class CustomFormatterTests
{
    private static readonly DateTime s_date = new(2026, 12, 8);

    [Fact]
    public void ItGivesTheSameTextAsInDotNetForEachValueThatHasText()
    {
        var provider = new CustomProvider((format, value) => $"<{format ?? "none"} {value!.GetType().Name}>");
        var options = new ContentOptions { FormatProvider = provider };
        var expected = string.Create(provider, $"{1.5:F2} {1.5} {s_date} {"a"} {"a":upper} {true:x} {new Complex(1, 2)}");

        Assert.Equal("<F2 Double> <none Double> <none DateTime> <none String> <upper String> <x Boolean> <none Complex>", expected);
        Assert.Equal(expected, options.Text($"{1.5:F2} {1.5} {s_date} {"a"} {"a":upper} {true:x} {new Complex(1, 2)}").ToString());
        Assert.Equal(expected, options.Format($"{1.5:F2} {1.5} {s_date} {"a"} {"a":upper} {true:x} {new Complex(1, 2)}").ToString());
    }

    /// <summary>A custom formatter for one type must not change how all the others look, or lose a value.</summary>
    [Fact]
    public void NullGivesTheUsualText()
    {
        var provider = new CustomProvider((_, _) => null);
        var options = new ContentOptions { FormatProvider = provider };
        var usual = ContentOptions.Default;
        object[] values = [1234.56789, 1.5f, 5m, 7, s_date, new DateOnly(2026, 12, 8), new Complex(1, 2), "a\nb", true, (1, 2)];

        InCulture.Run("de-DE", () =>
        {
            Assert.All(values, value =>
            {
                Assert.Equal(usual.Text($"{value} {value,12}"), options.Text($"{value} {value,12}"));
                Assert.Equal(TextContentWriter.Render(value), TextContentWriter.Render(value, options));
                Assert.Equal(Table(usual, value, null), Table(options, value, null));
            });
            Assert.Equal("1234.57 12/2026 <1.0; 2.0>", options.Text($"{1234.56789:F2} {s_date:MM/yyyy} {new Complex(1, 2):F1}").ToString());
            Assert.Contains("rounded to 6", Table(options, 1234.56789, null), StringComparison.Ordinal);
            return 0;
        });
    }

    [Fact]
    public void ItIsAskedOnceForEachValue()
    {
        var calls = new List<string?>();
        var options = new ContentOptions
        {
            FormatProvider = new CustomProvider((format, _) =>
            {
                calls.Add(format);
                return null;
            }),
        };

        _ = options.Text($"{"a":upper} {1.5:F2} {1.5} {true}");
        _ = options.GetContent(1.5);
        _ = Table(options, 1.5, "");
        Assert.Equal(["upper", "F2", null, null, null, null], calls);
    }

    [Fact]
    public void AFormatterComesBeforeItUnlessItUsesTheFormat()
    {
        var options = new ContentOptions
        {
            FormatProvider = new CustomProvider((format, value) => format is "upper" ? $"{value}".ToUpperInvariant() : format is null ? "custom" : null),
            Formatters = ContentFormatters.Empty.With<string>((text, inner) => Paragraph($"[{text}] " + inner.GetContent(text).Blocks.OfType<ParagraphBlock>().Single().Lines[0])),
        };

        // The second format means nothing to it, so the formatter comes next. Its usual content is the custom text.
        Assert.Equal("A|[a] custom|[a] custom", options.Text($"{"a":upper}|{"a":other}|{"a"}").ToString());
        Assert.Equal("A|[a] custom|[a] custom", options.Format($"{"a":upper}|{"a":other}|{"a"}").ToString());
    }

    [Fact]
    public void AFormattableStringGoesToItWholeAndThenInParts()
    {
        FormattableString text = $"{RichText.Strong("dose")} {1.5} {1.5:F2}";
        var parts = new ContentOptions { FormatProvider = new CustomProvider((format, value) => value is double ? $"<{format}>" : null) };
        var whole = new ContentOptions { FormatProvider = new CustomProvider((format, value) => value is FormattableString ? $"whole {format}" : null) };

        Assert.Equal(@"**dose** \<> \<F2>" + "\n", MarkdownContentWriter.Render(text, parts));
        Assert.Equal(parts.Format(text), parts.Text($"{text}"));
        Assert.Equal(parts.Format(text), parts.Text($"{text:x}"));
        Assert.Equal("whole \n", TextContentWriter.Render(text, whole));
        Assert.Equal("whole  whole x", whole.Text($"{text} {text:x}").ToString());
    }

    [Fact]
    public void ItNeverReplacesContentOrNothing()
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, _) => "custom") };
        var note = new Note();

        Assert.Equal("a|note|note||", options.Text($"{RichText.Strong("a"):x}|{note}|{note:x}|{(object?)null}|{(string?)null:x}").ToString());
        Assert.Equal([RunStyle.Strong], options.Text($"{RichText.Strong("a"):x}").Runs.Select(run => run.Style));
        Assert.Equal("note\n", TextContentWriter.Render(note, options));
        Assert.Equal("a\n", TextContentWriter.Render(new CodeBlock("a"), options).Replace("    ", "", StringComparison.Ordinal));
        Assert.Empty(options.GetContent(null).Blocks);
        Assert.Equal("", Cell(options, null, null).ToString());

        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var page = new TextContentWriter(output, options))
        {
            page.WriteLine("a");
            page.WriteLine((object)"a");
        }

        Assert.Equal("a\ncustom\n", output.ToString());
    }

    /// <summary>The table writes its notes itself, with the numbers that it counted.</summary>
    [Fact]
    public void ItDoesNotChangeTheNotesOfATable()
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, value) => value is double ? null : "custom") };

        Assert.EndsWith(
            "\nSome numbers are rounded to 6 significant digits or to a whole number.\n", Table(options, 1234.56789, null), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("F2")]
    public void ATableDoesNotSayThatItRoundedACustomText(string? format)
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, _) => "about 1") };
        var table = TableBlock.Create(options, [1234.56789], new ContentColumn<double>("a", value => value) { Format = format });

        Assert.Equal("about 1", table.Rows[0][0].ToString());
        Assert.Null(table.RoundedDigits);
        Assert.Equal(CellAlignment.End, table.Columns[0].Alignment);
    }

    [Fact]
    public void ItsTextIsEscapedAsAnyOtherString()
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, _) => "<b>\u001B[31m\u200E\u202E*a*") };

        Assert.Equal("<b>\\u001B[31m\\u200E\\u202E*a*\n", TextContentWriter.Render(1.5, options));
        Assert.Equal("<b>\\u001B[31m\\u200E\\u202E*a*\n", TextContentWriter.Render(options.Text($"{1.5:F2}"), options));
        Assert.Equal(TextContentWriter.Render("<b>\u001B[31m\u200E\u202E*a*"), TextContentWriter.Render(s_date, options));
        Assert.Equal(HtmlContentWriter.Render("<b>\u001B[31m\u200E\u202E*a*"), HtmlContentWriter.Render(1.5, options));
        Assert.Equal(MarkdownContentWriter.Render("<b>\u001B[31m\u200E\u202E*a*"), MarkdownContentWriter.Render(1.5, options));
        Assert.Contains("\\u202E", Table(options, 1.5, null), StringComparison.Ordinal);
    }

    /// <summary>A complex number asks for its parts in its own <c>ToString</c>. The text of a part is not from .NET either.</summary>
    [Fact]
    public void TheTextOfAPartIsEscapedToo()
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, value) => value is double ? "\u200Ea" : null) };

        Assert.Equal("<\\u200Ea; \\u200Ea>\n", TextContentWriter.Render(options.Text($"{new Complex(1, 2)}"), options));
    }

    /// <summary>A culture with a custom formatter that declines every value must look as the culture alone.</summary>
    [Fact]
    public void APartThatItDeclinesKeepsTheDirectionMarksOfItsCulture()
    {
        var hebrew = CultureInfo.GetCultureInfo("he-IL");
        var value = new Complex(-1, -2);
        var alone = new ContentOptions { FormatProvider = hebrew };
        var declines = new ContentOptions { FormatProvider = new CustomProvider((_, _) => null, hebrew) };
        var mixed = new ContentOptions { FormatProvider = new CustomProvider((_, part) => part is -1.0 ? "\u200Ea" : null, hebrew) };

        Assert.Equal("<\u200E-1; \u200E-2>\n", TextContentWriter.Render(value, alone));
        Assert.Equal(TextContentWriter.Render(value, alone), TextContentWriter.Render(value, declines));
        Assert.Equal(TextContentWriter.Render(alone.Text($"{value} {value,16:F1}"), alone), TextContentWriter.Render(declines.Text($"{value} {value,16:F1}"), declines));
        Assert.Equal(Table(alone, value, null), Table(declines, value, null));
        Assert.Equal(Table(alone, value, "F1"), Table(declines, value, "F1"));

        // Only the mark from the custom text is an escape.
        Assert.Equal("<\\u200Ea; \u200E-2>\n", TextContentWriter.Render(value, mixed));
        Assert.Equal("<\\u200Ea; \u200E-2>\n", TextContentWriter.Render(mixed.Text($"{value}"), mixed));
    }

    /// <summary>
    /// Some types look for a custom formatter in their own <c>ToString</c> and pass themselves to it. The guard in the type fails
    /// the test if the two call each other without end, because a stack overflow would stop the test process.
    /// </summary>
    [Fact]
    public void AValueThatAsksForItselfHasItsOwnText()
    {
        var declines = new ContentOptions { FormatProvider = new CustomProvider((_, _) => null) };
        var numbers = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE").NumberFormat };

        foreach (var options in new[] { declines, numbers })
        {
            Assert.Equal("normal normal", options.Text($"{new AsksForItself(false)} {new AsksForItself(false):x}").ToString());
            Assert.Equal("normal normal", options.Text($"{new AsksForItself(true)} {new AsksForItself(true):x}").ToString());
        }
    }

    /// <summary>A value can hold another value that holds the number, and each asks for its parts in its own <c>ToString</c>.</summary>
    [Fact]
    public void APartInsideAPartGoesToItToo()
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, value) => value is double.NaN ? "not measured" : null) };
        var range = new Holder(double.NaN);

        Assert.Equal("(not measured)", options.Text($"{range}").ToString());
        Assert.Equal("((not measured) <not measured; 1.0>)", options.Text($"{new Holder(range, new Complex(double.NaN, 1)):F1}").ToString());
        Assert.Equal("((not measured))\n", TextContentWriter.Render(new Holder(range), options));
        Assert.Equal("((not measured))", Cell(options, new Holder(range), null).ToString());
    }

    [Fact]
    public void AValueInsideAnotherThatAsksForItselfHasItsOwnText()
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, _) => null) };

        Assert.Equal("(normal)", options.Text($"{new Holder(new AsksForItself(false))}").ToString());
        Assert.Equal("((normal))", options.Text($"{new Holder(new Holder(new AsksForItself(true)))}").ToString());
    }

    [Fact]
    public void ANullPartNeverGoesToIt()
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, value) => value is null ? "MISSING" : null) };

        Assert.Equal("ab ab", options.Text($"{new HasANullPart()} {new HasANullPart():x}").ToString());
        Assert.Equal("ab\n", TextContentWriter.Render(new HasANullPart(), options));
    }

    [Fact]
    public void SeveralLinesStayOnOneLineInTextAndKeepTheirPlacesAsAValue()
    {
        var options = new ContentOptions { FormatProvider = new CustomProvider((_, _) => "a  b\nc  d\n") };

        Assert.Equal("x a  b\\nc  d\\n\n", TextContentWriter.Render(options.Text($"x {1.5}"), options));
        Assert.Equal("a  b\nc  d", Assert.IsType<CodeBlock>(Assert.Single(options.GetContent(1.5).Blocks)).Text);
    }

    [Fact]
    public void ACultureCanHaveOne()
    {
        var options = new ContentOptions { FormatProvider = new CustomCulture() };

        Assert.Equal("yes 1,5 08.12.2026 <1,5; 2>", options.Text($"{true} {1.5} {s_date} {new Complex(1.5, 2)}").ToString());
    }

    private static RichContent Paragraph(RichText text) => RichContent.Create(new ParagraphBlock(text));

    private static RichText Cell(ContentOptions options, object? value, string? format) =>
        TableBlock.Create(options, [0], new ContentColumn<int>("a", _ => value) { Format = format }).Rows[0][0];

    private static string Table(ContentOptions options, object? value, string? format) =>
        TextContentWriter.Render(TableBlock.Create(options, [0], new ContentColumn<int>("a", _ => value) { Format = format }), options);

    private sealed class Note : IContentSource
    {
        public RichContent ToContent(ContentOptions options) => Paragraph("note");
    }

    /// <param name="usesCast">Whether it casts the provider, and does not ask it with <c>GetFormat</c>.</param>
    private sealed class AsksForItself(bool usesCast) : IFormattable
    {
        private int _depth;

        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            Assert.True(++_depth < 5, "The value and the provider call each other without end.");
            var formatter = (usesCast ? formatProvider : formatProvider?.GetFormat(typeof(ICustomFormatter))) as ICustomFormatter;
            var text = formatter?.Format(format, this, formatProvider) ?? "normal";
            _depth--;
            return text;
        }
    }

    private sealed class Holder(params object[] parts) : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider) =>
            "(" + string.Join(' ', parts.Select(part => Part(part, format, formatProvider))) + ")";

        private static string Part(object part, string? format, IFormatProvider? provider)
        {
            var text = new DefaultInterpolatedStringHandler(0, 1, provider);
            text.AppendFormatted(part, format: format);
            return text.ToStringAndClear();
        }
    }

    private sealed class HasANullPart : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider) => string.Create(formatProvider, $"a{(object?)null}b");
    }

    private sealed class CustomCulture() : CultureInfo("de-DE"), ICustomFormatter
    {
        public override object? GetFormat(Type? formatType) => formatType == typeof(ICustomFormatter) ? this : base.GetFormat(formatType);

        public string Format(string? format, object? arg, IFormatProvider? formatProvider) => arg is true ? "yes" : null!;
    }
}
