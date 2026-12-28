// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axiotypic.DataFrames;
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

    [Theory]
    [InlineData("points")]
    [InlineData("line")]
    [InlineData("ecdf")]
    [InlineData("rectangles")]
    [InlineData("bars")]
    [InlineData("box plot")]
    [InlineData("histogram")]
    public void SixSeriesDifferWithoutColorAndThirtySixDifferWithIt(string kind)
    {
        // The empty layers before the mark give it a later place, and draw nothing.
        var empty = Mark.Points(Column.Copy(Array.Empty<int>()), Column.Copy(Array.Empty<int>()));
        var drawings = Enumerable.Range(0, 36).Select(series =>
        {
            var before = kind is "bars" or "box plot" ? Mark.Bars(Array.Empty<string>(), Array.Empty<int>()) : empty;
            return SvgFile.Write(Layout(Panel.Create([.. Enumerable.Repeat(before, series), Make(kind)])).Picture);
        }).ToArray();

        Assert.Equal(6, drawings.Take(6).Select(WithoutColor).Distinct().Count());
        Assert.Equal(36, drawings.Distinct().Count());
    }

    [Fact]
    public void APatternIsClippedToEachBinOverOneFill()
    {
        var bins = Bins.Edges<int>([0, 1, 2, 4]);
        var histogram = Mark.Histogram<int>([0, 1, 1, 3], bins, HistogramScale.Count);
        var first = Read(Panel.Create(histogram));
        var second = Read(Panel.Create(Mark.RuleY(0), histogram));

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
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void ABitmapOfManyBoxesHasThePatternOfOneBox(int style)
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
            var panel = Panel.Create([.. Enumerable.Range(0, style).Select(i => Mark.RuleX(-1 - i)), boxes])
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
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void AHistogramWithManyBinsDrawsAsABitmap(int style)
    {
        var edges = Bins.Edges<int>([.. Enumerable.Range(0, 301)]);
        var values = Enumerable.Range(0, 300).SelectMany(bin => Enumerable.Repeat(bin, 1 + (bin % 40))).ToArray();
        var histogram = Mark.Histogram(Column.Copy(values), edges, HistogramScale.Count);
        var layout = Layout(Panel.Create([.. Enumerable.Range(0, style).Select(_ => Mark.RuleY(0)), histogram]));

        using var bitmap = layout.ToBitmap(2, Token);
        Assert.Equal(2 * _size.Width, bitmap.Width);
    }

    [Fact]
    public void ASeventhTitledSeriesOfTheSameKindIsReported()
    {
        var lines = Enumerable.Range(0, 8).Select(i => Make("line").WithTitle($"Series {i}")).ToArray();
        Assert.Empty(Layout(Panel.Create(lines.AsSpan(0, 6))).Diagnostics);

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
        var light = SvgFile.Write(figure.Prepare().Layout(_size, style, CultureInfo.InvariantCulture, Token).Picture);
        var dark = SvgFile.Write(
            figure.WithTheme(PlotTheme.Dark).Prepare().Layout(_size, style, CultureInfo.InvariantCulture, Token).Picture);

        Assert.NotEqual(light, dark);
        Assert.Equal(WithoutColor(light), WithoutColor(dark));
    }

    [Fact]
    public void EveryStyleHasTheSameBytesOnEveryRunner()
    {
        var bytes = Encoding.UTF8.GetBytes(SvgFile.Write(Layout(Styled()).Picture));

        Assert.Equal("C1A9F13A00A3CB9B4D6A2423C475BD66565958F75AC2440445F6A8974666EA8B", Convert.ToHexString(SHA256.HashData(bytes)));
    }

    [Fact]
    public void APatternOnAnEnormousPageEnds()
    {
        var panel = Panel.Create(Mark.RuleY(0), Make("rectangles"));
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(), new(1e300, 1e300), new FixedTextMeasurer(), out _, Token);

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
            "rectangles" => Mark.Rectangles([0], [1], [1], [2]),
            "bars" => Mark.Bars(["a", "b"], [1, 2]),
            "box plot" => Mark.BoxPlot([1, 2, 3, 4, 20]),
            "histogram" => Mark.Histogram<int>([0, 1], Bins.Edges<int>([0, 1, 2]), HistogramScale.Count),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static PlotLayout Layout(Panel panel)
    {
        return Figure.Single(panel).Prepare().Layout(_size, new(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture);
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
