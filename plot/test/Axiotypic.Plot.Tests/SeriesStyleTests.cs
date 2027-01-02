// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot.Raster;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public partial class SeriesStyleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly SizeD _size = new(640, 480);

    public static TheoryData<string> Kinds => ["points", "line", "ecdf", "range", "rectangles", "bars", "box plot", "histogram"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void SixSeriesDifferWithoutColorAndThirtySixDifferWithIt(string kind)
    {
        var drawings = Enumerable.Range(0, 36)
            .Select(place => SvgFile.Write(Layout(SeriesPlace.Prepare(place, Make(kind), HasCategories(kind))).Picture)).ToArray();

        Assert.Equal(6, drawings.Take(6).Select(WithoutColor).Distinct().Count());
        Assert.Equal(36, drawings.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AnUntitledLayerTakesAColorButNoStyle(string kind)
    {
        // A mark after untitled layers has the next color but the look of the first series, with a title or without one.
        var before = SeriesPlace.Empty(HasCategories(kind));
        foreach (var layer in new[] { Make(kind), Make(kind).WithTitle(" "), Make(kind).WithTitle("Series") })
        {
            var drawings = Enumerable.Range(0, 6)
                .Select(count => SvgFile.Write(Layout(Panel.Create([.. Enumerable.Repeat(before, count), layer, before])).Picture)).ToArray();

            Assert.Equal(6, drawings.Distinct().Count());
            Assert.Single(drawings.Select(WithoutColor).Distinct());
        }
    }

    [Fact]
    public void AnUntitledLineIsSolidUnlessTheCallerSetsItsDashes()
    {
        var line = Make("line");
        var page = Read(Panel.Create(line, line, line.WithDashes(LineDashes.Dotted), line, line.WithTitle("First"), line, line.WithTitle("Second")));

        // The axes come first, and the two samples of the legend last.
        var dashes = page.Root!.Elements().Where(e => e.Attribute("stroke") is not null).Skip(1)
            .Select(e => e.Attribute("stroke-dasharray")?.Value);
        Assert.Equal([null, null, "1 4", null, null, null, "6 4", null, "6 4"], dashes);
    }

    [Fact]
    public void UntitledLayersAmongTheSeriesLeaveEachSeriesDistinct()
    {
        // An untitled layer moves the colors on but not the styles, so the two no longer go round together. The six colors and the
        // six styles are still enough for the series among the first 36 layers.
        for (var count = 1; count <= 6; count++)
        {
            for (var place = 0; place < 36; place++)
            {
                Check(i => i == place ? count : 0);
            }

            Check(i => i % count == 0 ? 1 : 0);
            Check(_ => count);
        }

        static void Check(Func<int, int> countBefore)
        {
            var line = Make("line");
            var layers = Enumerable.Range(0, 36)
                .SelectMany(i => Enumerable.Repeat(line, countBefore(i)).Append(line.WithTitle($"Series {i}")));
            var series = Figure.Single(Panel.Create([.. layers])).Prepare().Panels[0].Layers.Where(layer => layer.Title is not null).ToArray();
            var looks = series.TakeWhile(layer => layer.Series < 36)
                .Select(layer => (Color: layer.Series % 6, Dashes: PanelPainter.Dashes(layer))).ToArray();

            Assert.Equal(Enum.GetValues<LineDashes>(), series.Take(6).Select(PanelPainter.Dashes));
            Assert.Equal(looks.Length, looks.Distinct().Count());
        }
    }

    [Fact]
    public void UntitledLayersInAGridWithASharedLegendTakeNoStyle()
    {
        var line = Make("line");
        var (first, second) = (line.WithTitle("First"), line.WithTitle("Second"));
        var figure = Figure.Grid(1, 2, Panel.Create(line, first, line, second), Panel.Create(line, second)).WithSharedLegend();
        var page = XDocument.Parse(SvgFile.Write(Layout(figure.Prepare(Token)).Picture));

        // The second series is dashed in both panels and in the legend. Nothing else is.
        Assert.Equal(["6 4", "6 4", "6 4"], page.Descendants().Attributes("stroke-dasharray").Select(dashes => dashes.Value));
    }

    [Fact]
    public void APatternIsClippedToEachBinOverOneFill()
    {
        var bins = Bins.Edges<int>([0, 1, 2, 4]);
        var histogram = Mark.Histogram<int>([0, 1, 1, 3], bins, HistogramScale.Count);
        var first = Read(Panel.Create(histogram));
        var second = Read(Panel.Create(SeriesPlace.Empty(categories: false), histogram.WithFillPattern(FillPattern.RisingLines)));

        Assert.Empty(Clips(first));
        Assert.Equal(3, Clips(second).Count());
        foreach (var (page, color) in new[] { (first, "#0072b2"), (second, "#d55e00") })
        {
            var fill = Assert.Single(page.Descendants(), e => e.Name.LocalName == "path" && e.Attribute("fill")?.Value == color);
            Assert.Equal(3, fill.Attribute("d")!.Value.Count(c => c == 'M'));
        }

        static IEnumerable<XElement> Clips(XDocument page)
        {
            return page.Descendants().Where(e => e.Name.LocalName == "clipPath");
        }
    }

    [Theory]
    [InlineData(FillPattern.RisingLines)]
    [InlineData(FillPattern.FallingLines)]
    [InlineData(FillPattern.Dots)]
    [InlineData(FillPattern.CrossedLines)]
    [InlineData(FillPattern.HorizontalLines)]
    public void ABitmapOfManyBoxesHasThePatternOfOneBox(FillPattern pattern)
    {
        // The lines go on from one box to the next, so boxes that touch must look like the one box that covers them. The page
        // puts the edge of each of the 40 boxes on a whole pixel, where no sample of a pixel can fall on the wrong side.
        var starts = Enumerable.Range(0, 40).ToArray();
        int[] ends = [.. starts.Select(start => start + 1)];
        using var many = Draw(Mark.Rectangles(starts, ends, new int[40], [.. Enumerable.Repeat(1, 40)]));
        using var one = Draw(Mark.Rectangles([0], [40], [0], [1]));

        Assert.Equal(Read(one), Read(many));

        static byte[] Read(RasterBitmap bitmap)
        {
            var pixels = new byte[bitmap.Width * bitmap.Height * 4];
            bitmap.CopyPixelsTo(pixels, bitmap.Width * 4);
            return pixels;
        }

        RasterBitmap Draw(Layer boxes)
        {
            var panel = Panel.Create(boxes.WithFillPattern(pattern))
                .WithX(Axis.Linear(new Range<int>(0, 40)))
                .WithY(Axis.Linear(new Range<int>(0, 1)));
            var prepared = Figure.Single(panel).Prepare();
            var size = new SizeD(400, 300);
            var area = Create(size).Panels[0].PlotArea;
            Assert.True(double.IsInteger(area.X) && double.IsInteger(area.Y));

            var layout = Create(new(size.Width + 320 - area.Width, size.Height + 200 - area.Height));
            Assert.Equal((320, 200), (layout.Panels[0].PlotArea.Width, layout.Panels[0].PlotArea.Height));
            return layout.ToBitmap(cancellationToken: Token);

            PlotLayout Create(SizeD page) => FigureLayout.Create(prepared, page, new FixedTextMeasurer(), out _, Token)!;
        }
    }

    [Theory]
    [InlineData(FillPattern.RisingLines)]
    [InlineData(FillPattern.Dots)]
    [InlineData(FillPattern.CrossedLines)]
    public void AHistogramWithManyBinsDrawsAsABitmap(FillPattern pattern)
    {
        var edges = Bins.Edges<int>([.. Enumerable.Range(0, 301)]);
        var values = Enumerable.Range(0, 300).SelectMany(bin => Enumerable.Repeat(bin, 1 + (bin % 40))).ToArray();
        var histogram = Mark.Histogram(Column.Copy(values), edges, HistogramScale.Count);
        var layout = Layout(Panel.Create(histogram.WithFillPattern(pattern)));

        using var bitmap = layout.ToBitmap(2, Token);
        Assert.Equal(2 * _size.Width, bitmap.Width);
    }

    [Fact]
    public void ASeventhTitledSeriesOfTheSameKindIsReported()
    {
        var lines = Enumerable.Range(0, 8).Select(i => Make("line").WithTitle($"Series {i}")).ToArray();
        Assert.Empty(Layout(Panel.Create(lines.AsSpan(0, 6))).Diagnostics);
        Assert.Empty(Layout(Panel.Create([Make("line"), .. lines[..6]])).Diagnostics);

        // The seventh has the color of the first and the dashes of the second. The eighth is not reported again.
        var problem = Assert.Single(Layout(Panel.Create(lines)).Diagnostics);
        Assert.Equal(PlotDiagnosticCode.IndistinctSeries, problem.Code);
        Assert.Equal(("panel-1", "layer-7", "legend"), (problem.Panel, problem.Layer, problem.Channel));
        Assert.Contains("'Series 6' looks like 'Series 1'", problem.Message, StringComparison.Ordinal);

        // Another kind of mark tells the seventh from the second. Layers with one title are one series.
        Assert.Empty(Layout(Panel.Create([.. lines[..6], Make("points").WithTitle("Points")])).Diagnostics);
        Assert.Empty(Layout(Panel.Create([.. Enumerable.Repeat(lines[0], 8)])).Diagnostics);
        Assert.Empty(Layout(Panel.Create([.. Enumerable.Repeat(Make("line"), 8)])).Diagnostics);
    }

    [Fact]
    public void ThemesChangeOnlyTheColorsOfEveryStyle()
    {
        var figure = Figure.Single(Styled());
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var light = SvgFile.Write(figure.Prepare(Token).Layout(_size, style, CultureInfo.InvariantCulture, Token).Picture);
        var dark = SvgFile.Write(
            figure.WithTheme(PlotTheme.Dark).Prepare(Token).Layout(_size, style, CultureInfo.InvariantCulture, Token).Picture);

        Assert.NotEqual(light, dark);
        Assert.Equal(WithoutColor(light), WithoutColor(dark));
    }

    [Fact]
    public void EveryStyleHasTheSameBytesOnEveryRunner()
    {
        var bytes = Encoding.UTF8.GetBytes(SvgFile.Write(Layout(Styled().WithoutMargins()).Picture));

        Assert.Equal("32A919024BCD31BF51A59FA5D6FEECFACF99A500C0CAB8633CA2F13B4D1A8E78", Convert.ToHexString(SHA256.HashData(bytes)));
    }

    [Fact]
    public void APatternOnAnEnormousPageEnds()
    {
        var panel = Panel.Create(Make("rectangles").WithFillPattern(FillPattern.RisingLines));
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(Token), new(1e300, 1e300), new FixedTextMeasurer(), out _, Token);

        Assert.NotNull(layout);
    }

    private static Panel Styled()
    {
        return Panel.Create(
        [
            .. Enumerable.Range(0, 6).SelectMany(i => new[]
            {
                Mark.Rectangles([i], [i + 1], [0.0], [1.5]).WithTitle($"Series {i}"),
                Mark.Line(Column.Copy([0, 6]), Column.Copy([i + 2, i + 2.5])).WithTitle($"Series {i}"),
                Mark.Points(Column.Copy([3]), Column.Copy([i + 2.25])).WithTitle($"Series {i}"),
            }),
        ]);
    }

    private static Layer Make(string kind)
    {
        return kind switch
        {
            "points" => Mark.Points(Column.Copy([0, 1]), Column.Copy([1, 2])),
            "line" => Mark.Line(Column.Copy([0, 1]), Column.Copy([1, 2])),
            "ecdf" => Mark.Ecdf([1, 2, 2, 3]),
            "range" => Mark.RangeY([1, 2], [1, 2], [3, 4], caps: true),
            "rectangles" => Mark.Rectangles([0], [1], [1], [2]),
            "bars" => Mark.Bars(["a", "b"], [1, 2]),
            "box plot" => Mark.BoxPlot([1, 2, 3, 4, 20]),
            "histogram" => Mark.Histogram<int>([0, 1], Bins.Edges<int>([0, 1, 2]), HistogramScale.Count),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static bool HasCategories(string kind) => kind is "bars" or "box plot";

    private static PlotLayout Layout(Panel panel) => Layout(Figure.Single(panel).Prepare());

    private static PlotLayout Layout(PreparedFigure figure)
    {
        return figure.Layout(_size, new(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture);
    }

    private static XDocument Read(Panel panel)
    {
        return XDocument.Parse(SvgFile.Write(Layout(panel).Picture));
    }

    private static string WithoutColor(string svg)
    {
        return Color().Replace(svg, "color");
    }

    [GeneratedRegex("#[0-9a-f]{6}|#[0-9a-f]{3}\\b")]
    private static partial Regex Color();
}
