// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Statistics;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class LayerStyleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SvgAndRasterPaintRedThenBlueOverWhite()
    {
        var line = Mark.Line(Column.Copy([0, 2]), Column.Copy([1, 1])).WithOpacity(0.5);
        var panel = Panel.Create(
            line.WithTitle("Red").WithColor(Colors.Red).WithLineWidth(6),
            line.WithTitle("Blue").WithColor(Colors.Blue).WithLineWidth(4))
            .WithX(Axis.Linear().WithMargin(0)).WithY(Axis.Linear(new Range<int>(0, 2)));
        var layout = Layout(Figure.Single(panel));
        var strokes = Read(layout).Descendants().Where(e => e.Attribute("stroke")?.Value is "#ff0000" or "#0000ff");

        // The first pair draws the data. The second pair draws the legend.
        Assert.Collection(strokes, Red, Blue, Red, Blue);

        // Three units into the first dash, away from its edges and the vertical axis.
        var area = Assert.Single(layout.Panels).PlotArea;
        using var bitmap = Rasterizer.Render(layout.Picture, cancellationToken: TestContext.Current.CancellationToken);
        var pixel = bitmap.GetRowSpan((int)(area.Y + (area.Height / 2))).Slice(4 * (int)(area.X + 3), 4);
        // Alpha is 128/255. Red over white gives (255, 127, 127). Blue leaves 127/255 of that and adds 128 blue.
        Assert.Equal<byte>([127, 63, 191, 255], pixel);

        static void Red(XElement e) => CheckStroke(e, "#ff0000", "6", null);
        static void Blue(XElement e) => CheckStroke(e, "#0000ff", "4", "6 6");

        static void CheckStroke(XElement e, string color, string width, string? dashes)
        {
            Assert.Equal(color, e.Attribute("stroke")?.Value);
            Assert.Equal(width, e.Attribute("stroke-width")?.Value);
            Assert.Equal("0.502", e.Attribute("stroke-opacity")?.Value);
            Assert.Equal(dashes, e.Attribute("stroke-dasharray")?.Value);
        }
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void ColorAndAlphaApplyToBothTheLayerAndItsLegendSample(PlotTheme theme)
    {
        var rule = Mark.RuleY(1).WithColor(Colors.Red).WithOpacity(1).WithLineWidth(8).WithTitle("Reference");
        var fill = Mark.Rectangles([0], [1], [0], [2]).WithTitle("Band").WithOpacity(0.5).WithColor(new(0, 0, 255, 128));
        var points = Mark.Points(Column.Copy([0]), Column.Copy([2])).WithColor(Colors.Lime).WithOpacity(0.5).WithTitle("Point");
        var svg = Read(Layout(Figure.Single(Panel.Create(rule, fill, points)).WithTheme(theme)));

        Assert.Collection(svg.Descendants().Where(e => e.Attribute("stroke")?.Value == "#ff0000"), Rule, Rule);
        Assert.Collection(svg.Descendants().Where(e => e.Attribute("fill")?.Value == "#0000ff"), Fill, Fill);
        Assert.Collection(svg.Descendants().Where(e => e.Attribute("stroke-opacity")?.Value == "0.251"), Pattern, Pattern);
        Assert.Collection(svg.Descendants().Where(e => e.Attribute("fill")?.Value == "#00ff00"), Point, Point);

        static void Rule(XElement e)
        {
            Assert.Equal("8", e.Attribute("stroke-width")?.Value);
            Assert.Null(e.Attribute("stroke-opacity"));
        }

        static void Fill(XElement e) => Assert.Equal("0.251", e.Attribute("fill-opacity")?.Value);

        static void Pattern(XElement e) => Assert.Equal("#ffffff", e.Attribute("stroke")?.Value);

        static void Point(XElement e)
        {
            Assert.Equal("0.502", e.Attribute("fill-opacity")?.Value);
            Assert.Equal("0.502", e.Attribute("stroke-opacity")?.Value);
        }
    }

    [Fact]
    public void ZeroOpacityHidesAllInkButKeepsTheRows()
    {
        var figure = Figure.Single(Panel.Create(
            Mark.RuleX(1).WithOpacity(0),
            Mark.Rectangles([0], [2], [0], [2]).WithOpacity(0),
            Mark.Points(Column.Copy([1]), Column.Copy([1])).WithTitle("Center").WithOpacity(0)));
        Assert.False(figure.Prepare(Token).IsEmpty);
        var svg = Read(Layout(figure));
        Assert.Single(svg.Descendants(), e => e.Attribute("stroke") is not null); // Only the axes.
        Assert.DoesNotContain(svg.Descendants(), e => e.Name.LocalName == "clipPath");
    }

    [Fact]
    public void RestylingAFitPreservesTheOriginalFigureItsKeyAndItsTable()
    {
        int[] x = [0, 1, 2];
        double[] y = [2, 3, 5];
        var fit = Mark.FittedLine(LinearRegression.Fit(x, y), new Range<int>(0, 2));
        var panel = Panel.Create(fit.WithKey("fit"));
        var original = Figure.Single(panel);
        var before = SvgFile.Write(Layout(original).Picture);
        var styled = fit.WithOpacity(0.1).WithColor(Colors.Blue).WithLineWidth(1.5).WithOpacity(0.5);
        var changed = panel.ReplaceLayer("fit", styled);
        var copy = Figure.Single(changed);

        Assert.NotEqual(styled, fit);
        Assert.Equal(fit.WithKey("fit").WithColor(Colors.Blue).WithOpacity(0.5).WithLineWidth(1.5), Assert.Single(changed.Layers));
        Assert.Equal(before, SvgFile.Write(Layout(original).Picture));
        Assert.NotEqual(before, SvgFile.Write(Layout(copy).Picture));
        Assert.Equal(TableEmitter.Write(original.Prepare(Token)), TableEmitter.Write(copy.Prepare(Token)));
        Assert.Equal(original.Prepare(Token).Summary, copy.Prepare(Token).Summary);
    }

    [Fact]
    public void DistinctStylesOfOneSeriesGetMatchingLegendRows()
    {
        var rule = Mark.RuleX(1).WithTitle("Limits");
        var panel = Panel.Create(rule.WithColor(Colors.Red), rule.WithColor(Colors.Blue), rule.WithColor(Colors.Red))
            .WithX(Axis.Linear(new Range<int>(0, 2)));
        var layout = Layout(Figure.Single(panel));
        var svg = Read(layout);

        Assert.Empty(layout.Diagnostics);
        Assert.Equal(2, layout.Labels.Count(label => label.Role == LabelRole.Legend));
        Assert.Equal(3, svg.Descendants().Count(e => e.Attribute("stroke")?.Value == "#ff0000"));
        Assert.Equal(2, svg.Descendants().Count(e => e.Attribute("stroke")?.Value == "#0000ff"));
    }

    [Fact]
    public void AColorOverrideCannotSilenceTheNoncolorWarning()
    {
        var lines = Enumerable.Range(0, 7).Select(i => Mark.RuleY(i).WithTitle($"Line {i}")
            .WithColor(i == 6 ? Colors.Blue : Colors.Red));
        var layout = Layout(Figure.Single(Panel.Create([.. lines])));

        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal(PlotDiagnosticCode.IndistinctSeries, warning.Code);
        Assert.Contains("'Line 6' looks like 'Line 1'", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-0.01)]
    [InlineData(8.01)]
    public void NonfiniteAndOutOfRangeValuesAreRejected(double value)
    {
        var rule = Mark.RuleX(0);
        Assert.Throws<ArgumentOutOfRangeException>("opacity", () => rule.WithOpacity(value));
        Assert.Throws<ArgumentOutOfRangeException>("width", () => rule.WithLineWidth(value));
    }

    [Fact]
    public void WidthMustBePositiveAndRequiresAStroke()
    {
        var rule = Mark.RuleY(0);
        Assert.Throws<ArgumentOutOfRangeException>("opacity", () => rule.WithOpacity(1.01));
        Assert.Throws<ArgumentOutOfRangeException>("width", () => rule.WithLineWidth(0));
        Assert.Throws<InvalidOperationException>(() => Mark.Bars(["A"], [1]).WithLineWidth(1));
        Assert.Throws<InvalidOperationException>(() => Mark.Points(Column.Copy([0]), Column.Copy([1])).WithLineWidth(1));
    }

    private static PlotLayout Layout(Figure figure) =>
        figure.Prepare().Layout(new(480, 360), new(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture);

    private static XDocument Read(PlotLayout layout) => XDocument.Parse(SvgFile.Write(layout.Picture));
}
