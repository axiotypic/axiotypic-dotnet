// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Plot.Svg;
using Axiotypic.Testing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks the titles and tick labels in DejaVu Sans.</summary>
/// <remarks>
/// The widths come from HarfBuzz 15 and the font's own tables, in units of 1/2048 of the em: a digit is 1303, a hyphen 739, a
/// minus sign 1716, a period or a comma 651. The ascent is 1901 and the descent 483. At a size of 20.48 a unit is 0.01.
/// </remarks>
public class LabelTests
{
    // The file has nine decimals for the place of a text.
    private const double Tolerance = 1e-8;

    private const string Arabic = "\u0664\u0662"; // The digits 4 and 2.
    private const string Hebrew = "\u05E9\u05DC\u05D5\u05DD";

    private static readonly TextStyle _style = new(DejaVuSans.Regular, 20.48);
    private static readonly TextStyle _replacing = new(DejaVuSans.Regular, 20.48) { UnsupportedText = UnsupportedText.Replace };
    private static readonly SizeD _page = new(800, 600);

    [Fact]
    public void EachTextStandsWhereTheFontSays()
    {
        // A line is 19.01 + 4.83 = 23.84 high. Above the plot area are 8 and a title of 23.84 + 4: 35.84. "20" is too low to need
        // more. Below it are 5 + 4, a line of labels, a title of 4 + 23.84 and 8: 68.68. On the left are 8, a title of 23.84 + 4,
        // "20" with 26.06 and 4 + 5: 70.9. On the right are half of "10" and 8: 21.03.
        var layout = Dose().Prepare().Layout(_page, _style);
        var area = layout.Panels[0].PlotArea;
        Assert.Equal((70.9, 35.84, 778.97, 531.32), (Round(area.X), Round(area.Y), Round(area.Right), Round(area.Bottom)));

        var texts = SvgFile.ReadTexts(layout.Picture);

        Assert.Equal(
            ["Response by dose", "Dose", "Response", "0", "2", "4", "6", "8", "10", "0", "10", "20"], texts.Select(text => text.Text));
        Assert.Equal(["Response"], texts.Where(text => text.ReadsUpward).Select(text => text.Text));

        // The titles are 185.3, 51.57 and 98.36 long. The center of the plot area is (424.935, 283.58).
        AssertAt(424.935 - 92.65, 8 + 19.01, texts[0]);
        AssertAt(424.935 - 25.785, 600 - 8 - 4.83, texts[1]);
        AssertAt(8 + 19.01, 283.58 + 49.18, texts[2]);

        // The labels of the x axis are centered under their ticks, which are 141.614 apart.
        for (var i = 0; i < 6; i++)
        {
            AssertAt(70.9 + (141.614 * i) - (i == 5 ? 13.03 : 6.515), 531.32 + 9 + 19.01, texts[3 + i]);
        }

        // Those of the y axis end 9 from it. The middle of a line is 19.01 − 11.92 = 7.09 above the baseline.
        AssertAt(61.9 - 13.03, 531.32 - (495.48 * 7 / 29) + 7.09, texts[9]);
        AssertAt(61.9 - 26.06, 531.32 - (495.48 * 17 / 29) + 7.09, texts[10]);
        AssertAt(61.9 - 26.06, 531.32 - (495.48 * 27 / 29) + 7.09, texts[11]);

        static double Round(double value)
        {
            return Math.Round(value, 9);
        }

        static void AssertAt(double x, double y, (string, PointD Baseline, bool) text)
        {
            Assert.Equal(x, text.Baseline.X, Tolerance);
            Assert.Equal(y, text.Baseline.Y, Tolerance);
        }
    }

    [Fact]
    public void LabelsWriteNumbersAsTheCultureDoes()
    {
        var figure = Figure.Single(Plot.Points([-1.0, 1.0], [-0.00000000000025m, 0]));

        Assert.Equal(["-1.0", "-0.5", "0.0", "0.5", "1.0"], TickLabels(figure, "x"));
        Assert.Equal(["\u22121,0", "\u22120,5", "0,0", "0,5", "1,0"], TickLabels(figure.WithCulture(Comma()), "x"));
        Assert.Equal(
            ["\u22122,5e\u221213", "\u22122e\u221213", "\u22121,5e\u221213", "\u22121e\u221213", "\u22125e\u221214", "0"],
            TickLabels(figure.WithCulture(Comma()), "y"));

        // The widths follow the text. The minus sign is wider than the hyphen: 1716 + 2 × 1303 + 651 = 4973.
        var layout = figure.WithCulture(Comma()).Prepare().Layout(_page, _style);
        var label = Assert.Single(layout.Labels, label => label.Text == "\u22120,5");
        Assert.Equal(49.73, label.Box.Width, Tolerance);

        // A sign can hold a period, and a separator a hyphen.
        var odd = Culture(separator: "-", minus: "neg.");
        Assert.Equal("neg.0-5", TickLabels(figure.WithCulture(odd), "x")[1]);
    }

    [Fact]
    public void EveryAttemptUsesTheCulture()
    {
        // PlotLayoutTests shows that this page needs the third attempt, which chooses its ticks in another way.
        var figure = Figure.Single(Plot.Points([8.235m, 8.631m], [0, 5])).WithCulture(Comma());

        var layout = FigureLayout.Create(figure.Prepare(), new(77, 300), new FixedTextMeasurer(), out _)!;

        Assert.Equal(["8,25", "8,50"], layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text));
    }

    [Fact]
    public void ACultureAddsNoGroupsAndNoOtherDigits()
    {
        // .NET writes a number with no format in the same way. It ignores the digits that a culture asks for.
        var culture = Comma();
        culture.NumberFormat.NumberGroupSeparator = "\u202F";
        culture.NumberFormat.NativeDigits = [.. Enumerable.Range(0x660, 10).Select(digit => ((char)digit).ToString())];
        culture.NumberFormat.DigitSubstitution = DigitShapes.NativeNational;
        var figure = Figure.Single(Plot.Points([0, 2_000_000], [0, 1])).WithCulture(culture);

        Assert.Equal(["0", "500000", "1000000", "1500000", "2000000"], TickLabels(figure, "x"));
        Assert.Equal("1500000", 1500000m.ToString(culture));
    }

    [Theory]
    [InlineData("10\u00A0000 \u20AC")] // A no-break space and a euro sign.
    [InlineData("10\u202F000")] // A narrow no-break space.
    [InlineData("\u200E-5")] // Some cultures put this mark before a minus sign.
    [InlineData("Temp\u00E9rature, for\u00EAt \u2212 \u03B1\u03B2 \u00B0C")]
    public void ATitleCanHaveAnyTextThatTheFontAndTypographySupport(string title)
    {
        var layout = Dose().WithTitle(title).Prepare().Layout(_page, _style);

        Assert.Equal(title, SvgFile.ReadTexts(layout.Picture)[0].Text);
        Assert.Empty(layout.Diagnostics);
    }

    [Fact]
    public void TheCultureOfTheThreadChangesNothing()
    {
        var expected = SvgFile.Write(Halves().Prepare().Layout(_page, _style).Picture);
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = Comma();
            Assert.Equal(expected, SvgFile.Write(Halves().Prepare().Layout(_page, _style).Picture));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AFigureKeepsItsOwnCopyOfTheCulture()
    {
        var culture = Comma();
        var figure = Halves().WithCulture(culture);
        culture.NumberFormat.NumberDecimalSeparator = ";";

        Assert.Equal(["0,0", "0,5", "1,0"], TickLabels(figure, "x", new(200, 300)));
        Assert.Equal(["0,0", "0,5", "1,0"], TickLabels(figure.WithTitle("New").ReplaceLayer("layer-1", Halves().Panels[0].Layers[0]), "x", new(200, 300)));
        Assert.NotEqual(figure, figure.WithCulture(culture));
        Assert.Equal(figure, figure.WithCulture(Comma()));
        Assert.Equal(figure.GetHashCode(), figure.WithCulture(Comma()).GetHashCode());
        Assert.Equal(Halves(), Halves().WithCulture(CultureInfo.InvariantCulture));
        Assert.NotEqual(Halves(), figure);
        Assert.Throws<ArgumentNullException>("culture", () => figure.WithCulture(null!));
    }

    [Theory]
    [InlineData("fr", false)] // A neutral culture, which has a language and no region.
    [InlineData("fr", true)]
    [InlineData("fr-FR", false)]
    [InlineData("fr-FR", true)]
    public void AFigureKeepsItsOwnCopyOfANamedCulture(string name, bool isReadOnly)
    {
        var culture = new CultureInfo(name);
        culture.NumberFormat.NumberDecimalSeparator = ",";

        // The caller can still change what a read-only culture wraps.
        var figure = Halves().WithCulture(isReadOnly ? CultureInfo.ReadOnly(culture) : culture);
        var hash = figure.GetHashCode();
        culture.NumberFormat.NumberDecimalSeparator = ";";

        Assert.Equal(["0,0", "0,5", "1,0"], TickLabels(figure, "x", new(200, 300)));
        Assert.Equal(hash, figure.GetHashCode());
    }

    [Fact]
    public void ADeclinedLabelStopsTheLayout()
    {
        var title = $"Dose {Hebrew}";
        var prepared = Dose().WithTitle(title).Prepare();

        Assert.False(prepared.TryLayout(_page, _style, out var layout, out var diagnostics));

        Assert.Null(layout);
        var diagnostic = Assert.Single(diagnostics);
        AssertLabel(diagnostic, title, 5, 4, null);
        Assert.Equal(TextDiagnosticCode.UnsupportedScript, diagnostic.Text!.Code);
        Assert.Equal("Hebr", diagnostic.Text.Script);
        Assert.StartsWith($"The title of the figure, '{title}', cannot be drawn. ", diagnostic.Message, StringComparison.Ordinal);
        Assert.EndsWith(diagnostic.Text.Message, diagnostic.Message, StringComparison.Ordinal);
        Assert.Equal(diagnostic.Message, Assert.Throws<PlotException>(() => prepared.Layout(_page, _style)).Message);
    }

    [Fact]
    public void ReplacementListsEachRangeOnceWithItsPlace()
    {
        // The page is so narrow that the x axis needs three attempts. The labels of the first two are not on the page.
        var panel = Plot.Points([0, 10], [0, 1])
            .WithX(Axis.Linear().WithTitle(Arabic))
            .WithY(Axis.Linear().WithTitle($"{Arabic} a {Hebrew}"));
        var figure = Figure.Single(panel).WithTitle(Arabic).WithCulture(Culture(separator: "\u066B", minus: "-"));
        var prepared = figure.Prepare();

        Assert.True(prepared.TryLayout(new(180, 210), _replacing, out var layout, out var diagnostics));

        Assert.Equal(diagnostics, layout.Diagnostics);
        Assert.All(diagnostics, item => Assert.Equal(PlotDiagnosticCode.UnsupportedLabel, item.Code));
        Assert.Equal(["0", "5", "10"], layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text));
        Assert.Equal(["0\u066B0", "0\u066B5", "1\u066B0"], layout.Labels.Where(label => label.Role == LabelRole.YTick).Select(label => label.Text));
        // The ranges are those of Typography. A character that scripts share, such as a digit or a space, joins the one beside it.
        Assert.Equal(
            [
                (null, null, Arabic, 0, 2),
                ("panel-1", "x", Arabic, 0, 2),
                ("panel-1", "y", $"{Arabic} a {Hebrew}", 0, 3),
                ("panel-1", "y", $"{Arabic} a {Hebrew}", 5, 4),
                ("panel-1", "y", "0\u066B0", 0, 3),
                ("panel-1", "y", "0\u066B5", 0, 3),
                ("panel-1", "y", "1\u066B0", 0, 3),
            ],
            diagnostics.Select(item => (item.Panel, item.Channel, item.Label!, item.Text!.Start, item.Text.Length)));
        Assert.All(diagnostics, item => Assert.Contains(" shows a replacement glyph. ", item.Message, StringComparison.Ordinal));

        // The picture has every label, with its original text.
        Assert.Equal(layout.Labels.Select(label => label.Text), SvgFile.ReadTexts(layout.Picture).Select(text => text.Text));
    }

    [Fact]
    public void AStyleThatRejectsTextFindsWhatTheOtherWouldReplace()
    {
        // The labels have a separator that Typography declines, unless the page has only room for whole numbers.
        var prepared = Figure.Single(Plot.Points([0, 10], [0, 1000])).WithCulture(Culture(separator: "\u066B", minus: "-")).Prepare();
        var (drawn, declined, small) = (0, 0, 0);
        for (var width = 60; width <= 500; width += 5)
        {
            for (var height = 40; height <= 400; height += 40)
            {
                var hasReplacement = prepared.TryLayout(new(width, height), _replacing, out var replaced, out var room);
                var isDrawn = prepared.TryLayout(new(width, height), _style, out _, out var rejected);

                Assert.Equal(hasReplacement && replaced!.Diagnostics.IsEmpty, isDrawn);
                var labels = rejected.TakeWhile(item => item.Code == PlotDiagnosticCode.UnsupportedLabel).ToArray();
                Assert.Equal(room.Where(item => item.Code == PlotDiagnosticCode.NotEnoughSpace).Select(item => item.Message), rejected.Skip(labels.Length).Select(item => item.Message));
                if (hasReplacement)
                {
                    Assert.Equal(replaced!.Diagnostics.Select(Describe), labels.Select(Describe));
                }

                _ = isDrawn ? drawn++ : hasReplacement ? declined++ : small++;
            }
        }

        Assert.True(drawn > 10 && declined > 10 && small > 10, $"{drawn} drawn, {declined} declined, {small} too small.");

        static (string?, string?, int, int) Describe(PlotDiagnostic item)
        {
            return (item.Channel, item.Label, item.Text!.Start, item.Text.Length);
        }
    }

    [Fact]
    public void ADeclinedLabelComesBeforeAPageThatIsTooSmall()
    {
        var figure = Dose().WithTitle(Hebrew);

        Assert.False(figure.Prepare().TryLayout(new(60, 60), _style, out _, out var diagnostics));

        Assert.Equal(
            [
                (PlotDiagnosticCode.UnsupportedLabel, null),
                (PlotDiagnosticCode.NotEnoughSpace, null), // Four boxes of 0.6 em do not fit in 44 units.
                (PlotDiagnosticCode.NotEnoughSpace, "x"),
                (PlotDiagnosticCode.NotEnoughSpace, "y"),
                (PlotDiagnosticCode.NotEnoughSpace, "x"),
                (PlotDiagnosticCode.NotEnoughSpace, "y"),
            ],
            diagnostics.Select(item => (item.Code, item.Channel)));
        Assert.All(diagnostics.Skip(1), item => Assert.True(item.Label is null && item.Text is null));
    }

    [Theory]
    [InlineData("Dose\nby day", 4, 1)]
    [InlineData("Dose\r\nby day", 4, 2)]
    [InlineData("\u2028Dose", 0, 1)]
    public void ALineBreakInATitleStopsEitherStyle(string title, int start, int length)
    {
        Assert.All([_style, _replacing], style =>
        {
            var figure = Figure.Single(Plot.Points([0, 1], [0, 1]).WithY(Axis.Linear().WithTitle(title)));
            Assert.False(figure.Prepare().TryLayout(_page, style, out _, out var diagnostics));

            var diagnostic = Assert.Single(diagnostics);
            AssertLabel(diagnostic, title, start, length, "y");
            Assert.Equal(TextDiagnosticCode.LineBreak, diagnostic.Text!.Code);
            Assert.Contains("cannot be drawn", diagnostic.Message, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t")]
    [InlineData("\u00A0\n")]
    public void ABlankTitleIsNotDrawn(string title)
    {
        var panel = Plot.Points([0, 1], [0, 1]);
        var blank = Figure.Single(panel.WithX(Axis.Linear().WithTitle(title)).WithY(Axis.Linear().WithTitle(title))).WithTitle(title);

        Assert.Equal(
            SvgFile.Write(Figure.Single(panel).Prepare().Layout(_page, _style).Picture),
            SvgFile.Write(blank.Prepare().Layout(_page, _style).Picture));
    }

    [Fact]
    public void ALongTitleFitsExactlyOrIsReported()
    {
        // "Response by dose" is 185.3 long and has a margin of 8 on each side. The x axis needs far less.
        var panel = Plot.Points([0, 1], [0, 1]);
        var prepared = Figure.Single(panel).WithTitle("Response by dose").Prepare();
        Assert.Equal(8, prepared.Layout(new(201.31, 300), _style).Labels[0].Box.X, 0.011);

        Assert.False(prepared.TryLayout(new(201.29, 300), _style, out _, out var diagnostics));
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, null, null), (diagnostic.Code, diagnostic.Channel, diagnostic.Label));

        // The turned title runs along the height.
        var turned = Figure.Single(panel.WithY(Axis.Linear().WithTitle("Response by dose"))).Prepare();
        Assert.NotNull(turned.Layout(new(300, 201.31), _style));
        Assert.False(turned.TryLayout(new(300, 201.29), _style, out _, out diagnostics));
        Assert.Equal("y", Assert.Single(diagnostics).Channel);
    }

    [Fact]
    public void AProblemWithTheStyleIsReportedForEachLabel()
    {
        var style = new TextStyle(DejaVuSans.Regular, 12) { Language = "tlh" };

        Assert.False(Dose().Prepare().TryLayout(_page, style, out _, out var diagnostics));

        Assert.All(diagnostics, item => Assert.Equal(TextDiagnosticCode.UnsupportedLanguage, item.Text!.Code));
        Assert.Equal(["Response by dose", "Dose", "Response"], diagnostics.Take(3).Select(item => item.Label));

        // With no text, nothing needs the style.
        Assert.NotNull(Figure.Single(Panel.Create()).Prepare().Layout(_page, style));
    }

    [Fact]
    public void AFeatureThatTheFontLacksStopsEitherStyle()
    {
        // DejaVu Sans has no small capitals. Replacement concerns the text, so it does not help.
        Assert.All([UnsupportedText.Reject, UnsupportedText.Replace], unsupported =>
        {
            var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = unsupported, Features = [new FontFeature("smcp")] };

            var error = Assert.Throws<PlotException>(() => Write(Dose(), style, out _));

            Assert.All(error.Diagnostics, item => Assert.Equal(TextDiagnosticCode.UnsupportedFeature, item.Text!.Code));
            Assert.Equal(["Response by dose", "Dose", "Response", "0"], error.Diagnostics.Take(4).Select(item => item.Label));
        });
    }

    [Theory]
    [InlineData("\u066B", "-", TextDiagnosticCode.UnsupportedScript)] // The Arabic decimal separator.
    [InlineData(".", "\u061C-", TextDiagnosticCode.UnsupportedScript)] // Some Arabic cultures put this mark before a minus sign.
    [InlineData("\u2E32", "-", TextDiagnosticCode.MissingGlyph)] // A turned comma, which the font lacks.
    [InlineData(".", "\uFE63", TextDiagnosticCode.MissingGlyph)] // A small hyphen, which the font lacks.
    public void ACultureWithASignThatCannotBeSetIsDeclinedOrReplaced(string separator, string minus, TextDiagnosticCode code)
    {
        var figure = Figure.Single(Plot.Points([-1.0, 1.0], [0, 1000])).WithCulture(Culture(separator, minus));

        var error = Assert.Throws<PlotException>(() => Write(figure, _style, out _));

        Assert.All(error.Diagnostics, item => Assert.Equal((PlotDiagnosticCode.UnsupportedLabel, "x", code), (item.Code, item.Channel, item.Text!.Code)));
        Assert.All(error.Diagnostics, item => Assert.Contains(separator == "." ? minus : separator, item.Label!, StringComparison.Ordinal));
        Assert.Equal(separator == "." ? 2 : 5, error.Diagnostics.Length);

        Write(figure, _replacing, out var length);
        Assert.True(length > 0);
        Assert.Equal(
            error.Diagnostics.Select(item => item.Label),
            figure.Prepare().Layout(_page, _replacing).Diagnostics.Select(item => item.Label));
    }

    [Theory]
    [InlineData(1e-160)]
    [InlineData(double.Epsilon)]
    [InlineData(1e160)]
    [InlineData(double.MaxValue)]
    public void ASizeThatCannotBeDrawnIsAnArgumentError(double size)
    {
        var prepared = Dose().Prepare();
        var style = new TextStyle(DejaVuSans.Regular, size);

        Assert.Throws<ArgumentException>("style", () => prepared.Layout(_page, style));
        Assert.Throws<ArgumentException>("style", () => prepared.TryLayout(_page, style, out _, out _));
    }

    [Theory]
    [InlineData(1e-140)]
    [InlineData(1e140)]
    public void AnExtremeSizeThatCanBeDrawnGivesAnAnswer(double size)
    {
        Assert.Equal(size < 1, Dose().Prepare().TryLayout(_page, new(DejaVuSans.Regular, size), out _, out _));
    }

    [Fact]
    public void TheChoiceToReplaceIsTheOnlyChangeToTheStyle()
    {
        // If the style gets another property, copy it in WithReplacement and add it here.
        Assert.Equal(
            ["Face", "Features", "Language", "Size", "UnsupportedText"],
            typeof(TextStyle).GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal));

        var style = new TextStyle(DejaVuSans.Regular, 9) { Language = "sr", Features = [new FontFeature("kern", 0)] };
        var copy = LabelLines.WithReplacement(style);

        Assert.Same(style.Face, copy.Face);
        Assert.Equal((9, "sr", UnsupportedText.Replace), (copy.Size, copy.Language, copy.UnsupportedText));
        Assert.Equal(style.Features, copy.Features);
    }

    [Fact]
    public void TheInkOfTwoLabelsNeverMeets()
    {
        Figure[] figures =
        [
            Dose(),
            Halves().WithCulture(Comma()),
            Figure.Single(Plot.Points([-0.5m, 99.5m], [double.Epsilon, 3 * double.Epsilon])).WithTitle("(gjpqy) \u00C5\u00C9"),
            Figure.Single(Plot.Points([-1000000000, 1000000010], [-123456.0, 5]).WithX(Axis.Linear().WithTitle("(gjpqy) \u00C5\u00C9"))),
        ];
        var pages = 0;
        foreach (var prepared in figures.Select(figure => figure.Prepare()))
        {
            for (var width = 60; width < 900; width += 37)
            {
                for (var height = 60; height < 700; height += 53)
                {
                    if (prepared.TryLayout(new(width, height), _style, out var layout, out _))
                    {
                        CheckInk(layout, new(width, height));
                        pages++;
                    }
                }
            }
        }

        Assert.True(pages > 300, $"Only {pages} pages had room.");

        static void CheckInk(PlotLayout layout, SizeD page)
        {
            var ink = layout.Labels.Select(FindInk).ToArray();
            for (var i = 0; i < ink.Length; i++)
            {
                Assert.True(ink[i].X > 0 && ink[i].Y > 0 && ink[i].Right < page.Width && ink[i].Bottom < page.Height);
                Assert.All(ink[..i], other => Assert.False(
                    Math.Min(ink[i].Right, other.Right) > Math.Max(ink[i].X, other.X)
                        && Math.Min(ink[i].Bottom, other.Bottom) > Math.Max(ink[i].Y, other.Y),
                    $"Two labels meet on a page of {page}."));
            }
        }

        static RectD FindInk(PlacedLabel label)
        {
            var ink = TextLayout.SingleLine(label.Text, _style).InkBounds!.Value;
            return label.Role != LabelRole.YTitle
                ? ink.ToRectD(label.Baseline)
                : RectD.FromCorners(
                    new(label.Baseline.X + ink.Top, label.Baseline.Y - ink.Left),
                    new(label.Baseline.X + ink.Bottom, label.Baseline.Y - ink.Right));
        }
    }

    [Fact]
    public void ATextIsSetOnce()
    {
        var lines = new LabelLines(_style);
        const string text = "Response by dose";
        Assert.Equal(185.3, lines.Measure(text), Tolerance);

        var start = AllocationCounter.Start();
        var length = lines.Measure(text);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
        Assert.Equal(185.3, length, Tolerance);
    }

    [Fact]
    public void ALayoutDoesNotKeepTheLinesThatItSet()
    {
        var (layout, lines) = Create();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(lines.IsAlive);
        Assert.NotEmpty(layout.Labels);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (PlotLayout, WeakReference) Create()
        {
            var lines = new LabelLines(_style);
            return (FigureLayout.Create(Dose().Prepare(), _page, lines, out _)!, new(lines));
        }
    }

    /// <summary>Writes a file, and checks that a call that fails writes nothing.</summary>
    private static void Write(Figure figure, TextStyle style, out long length)
    {
        using var stream = new MemoryStream();
        try
        {
            PlotSvg.Write(figure, stream, _page, style);
        }
        catch (PlotException)
        {
            Assert.Equal(0, stream.Length);
            throw;
        }

        length = stream.Length;
    }

    private static Figure Dose()
    {
        return Figure.Single(
                Plot.Points([0, 1, 10], [10.0, -7.0, 22.0])
                    .WithX(Axis.Linear().WithTitle("Dose"))
                    .WithY(Axis.Linear().WithTitle("Response")))
            .WithTitle("Response by dose");
    }

    private static Figure Halves()
    {
        return Figure.Single(Plot.Points([0.0, 1.0], [0, 5]));
    }

    private static CultureInfo Comma()
    {
        return Culture(separator: ",", minus: "\u2212");
    }

    // Named cultures take their data from the machine, which can differ, so the tests write their own.
    private static CultureInfo Culture(string separator, string minus)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = separator;
        culture.NumberFormat.NegativeSign = minus;
        return culture;
    }

    private static ImmutableArray<string> TickLabels(Figure figure, string channel, SizeD? page = null)
    {
        var role = channel == "x" ? LabelRole.XTick : LabelRole.YTick;
        return [.. figure.Prepare().Layout(page ?? _page, _style).Labels.Where(label => label.Role == role).Select(label => label.Text)];
    }

    private static void AssertLabel(PlotDiagnostic diagnostic, string label, int start, int length, string? channel)
    {
        Assert.Equal(PlotDiagnosticCode.UnsupportedLabel, diagnostic.Code);
        Assert.Equal(label, diagnostic.Label);
        Assert.Equal((start, length), (diagnostic.Text!.Start, diagnostic.Text.Length));
        Assert.Equal((channel is null ? null : "panel-1", channel), (diagnostic.Panel, diagnostic.Channel));
        Assert.True(diagnostic.Layer is null && diagnostic.Row is null);
    }
}
