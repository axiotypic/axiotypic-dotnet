// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Tests;

public class HistogramSeparatorTests
{
    private const int PixelsPerUnit = 4;

    private static readonly Rgba32 _blue = new(0, 114, 178, 255);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PlotTheme.Light, false)]
    [InlineData(PlotTheme.Dark, false)]
    [InlineData(PlotTheme.Light, true)]
    public void TheBackgroundSeparatesTheBinsAndTheFillReachesTheOuterEdges(PlotTheme theme, bool reverse)
    {
        var axis = Axis.Linear(new Range<int>(-1, 4));
        var panel = Panel.Create(Mark.Histogram([0, 1, 2], Bins.Edges([0, 1, 2, 3]), HistogramScale.Count))
            .WithX(reverse ? axis.Reverse() : axis);
        var layout = Layout(Figure.Single(panel).WithTheme(theme), new(640, 480));
        using var bitmap = layout.ToBitmap(PixelsPerUnit, Token);
        var place = layout.Panels[0];
        var fill = Pixel(0.5, 0);
        var background = PanelPainter.Background(theme);
        Assert.NotEqual(background, fill);

        foreach (var edge in new[] { 1, 2 })
        {
            Assert.Equal(background, Pixel(edge, 0));
            Assert.Equal(fill, Pixel(edge, -1));
            Assert.Equal(fill, Pixel(edge, 1));
        }

        // Half a unit inside an outer edge is fill, and half a unit outside is not.
        var inward = reverse ? -0.5 : 0.5;
        Assert.Equal([fill, background], [Pixel(0, inward), Pixel(0, -inward)]);
        Assert.Equal([fill, background], [Pixel(3, -inward), Pixel(3, inward)]);

        // Reads the row halfway up the bins.
        Rgba32 Pixel(double value, double offset) => Read(bitmap, new(place.X!.ToPosition(value) + offset, place.Y!.ToPosition(0.5)));
    }

    [Fact]
    public void AThousandNarrowBinsKeepTheirFill()
    {
        var edges = Enumerable.Range(0, 1001).ToArray();
        // Only the width matters. A low page keeps the bitmap small.
        var layout = Layout(
            Figure.Single(Panel.Create(Mark.Histogram(edges[..^1], Bins.Edges(edges), HistogramScale.Count))), new(640, 60));
        using var bitmap = layout.ToBitmap(PixelsPerUnit, Token);
        var place = layout.Panels[0];
        var row = place.Y!.ToPosition(0.5);
        var (left, right) = (place.X!.ToPosition(0) + 1, place.X.ToPosition(1000) - 1);

        for (var x = left; x < right; x += 1.0 / PixelsPerUnit)
        {
            Assert.Equal(_blue, Read(bitmap, new(x, row)));
        }

        Assert.Empty(Separators(layout));
    }

    [Theory]
    [InlineData(5.0, 2)]
    [InlineData(4.9, 0)]
    public void ABinNarrowerThanFiveUnitsHasNoLineBesideIt(double width, int lines)
    {
        // The second of three bins has this width on the page, and the other two are wide.
        double Length(double end) => Layout(Histogram(end), new(640, 480)).Panels[0].PlotArea.Width;
        var share = width / Length(0.5);

        var separators = Separators(Layout(Histogram(0.5 + share), new(640, 480)));

        Assert.Equal(lines, separators.Length);

        static Figure Histogram(double end) => Figure.Single(
            Panel.Create(Mark.Histogram([0.1, 0.5, 0.9], Bins.Edges(end == 0.5 ? [0, 0.5, 1] : [0, 0.5, end, 1]), HistogramScale.Count))
                .WithX(Axis.Linear(new Range<int>(0, 1))));
    }

    [Fact]
    public void ALineIsAsHighAsTheTallerBinAndStaysInsideTheLimits()
    {
        // The bins hold 1, 3, 0, 0 and 2 values. Nothing separates the two empty ones.
        var bins = Bins.Edges([0, 1, 2, 3, 4, 5]);
        var panel = Panel.Create(Mark.Histogram([0, 1, 1, 1, 4, 4], bins, HistogramScale.Count));
        Check(panel, [(1, 3), (2, 3), (4, 2)]);
        Check(panel.WithY(Axis.Linear(new Range<int>(0, 2)).Reverse()), [(1, 2), (2, 2), (4, 2)]);

        // The first limit is on an edge, so only one of its two bins is visible.
        Check(panel.WithX(Axis.Linear(new Range<double>(1, 4.5))), [(2, 3), (4, 2)]);

        static void Check(Panel panel, (int Edge, int Top)[] expected)
        {
            var layout = Layout(Figure.Single(panel), new(640, 480));
            var (x, y) = (layout.Panels[0].X!, layout.Panels[0].Y!);
            var lines = Separators(layout);
            Assert.Equal(expected.Length, lines.Length);
            foreach (var ((edge, top), line) in expected.Zip(lines))
            {
                FixedTextLayout.CheckSegment(line, new(x.ToPosition(edge), y.ToPosition(0)), new(x.ToPosition(edge), y.ToPosition(top)));
            }
        }
    }

    [Fact]
    public void ALineCoversThePatternAndHasTheOpacityOfItsLayer()
    {
        var empty = Mark.Points(Column.Copy(Array.Empty<int>()), Column.Copy(Array.Empty<int>()));
        var histogram = Mark.Histogram([0, 1], Bins.Edges([0, 1, 2]), HistogramScale.Density).WithOpacity(0.5);
        var layout = Layout(Figure.Single(Panel.Create(empty, histogram)), new(640, 480));

        // It is the last thing that the layer draws. The labels follow it.
        var marks = Document(layout).Root!.Elements().ToArray();
        var separator = Assert.Single(marks, IsSeparator);
        Assert.Equal("0.502", separator.Attribute("stroke-opacity")!.Value);
        var pattern = Array.FindLastIndex(
            marks, mark => mark.DescendantsAndSelf().Any(element => element.Attribute("clip-path") is not null));
        Assert.True(pattern >= 0, "The histogram has no pattern.");
        Assert.True(Array.IndexOf(marks, separator) > pattern);
    }

    [Fact]
    public void RectanglesThatTouchHaveNoLine()
    {
        var panel = Panel.Create(Mark.Rectangles([0, 1], [1, 2], [0, 0], [1, 1]));

        Assert.Empty(Separators(Layout(Figure.Single(panel), new(640, 480))));
    }

    private static PointD[][] Separators(PlotLayout layout) =>
    [
        .. Document(layout).Root!.Elements().Where(IsSeparator)
            .SelectMany(path => path.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries)).Select(SvgFile.ReadPart),
    ];

    private static bool IsSeparator(XElement element) =>
        element.Name.LocalName == "path" && element.Attribute("stroke")?.Value is "#fff" or "#ffffff";

    private static XDocument Document(PlotLayout layout) => XDocument.Parse(SvgFile.Write(layout.Picture));

    private static Rgba32 Read(RasterBitmap bitmap, PointD place)
    {
        var pixel = bitmap.GetRowSpan((int)(place.Y * PixelsPerUnit)).Slice(4 * (int)(place.X * PixelsPerUnit), 4);
        return new(pixel[0], pixel[1], pixel[2], pixel[3]);
    }

    private static PlotLayout Layout(Figure figure, SizeD size)
    {
        var layout = FigureLayout.Create(figure.Prepare(), size, new FixedTextMeasurer(), out var diagnostics, Token);
        Assert.Empty(diagnostics);
        Assert.NotNull(layout);
        return layout;
    }
}
