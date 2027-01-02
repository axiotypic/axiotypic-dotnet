// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Tests;

public class BackgroundTests
{
    private const string Navy = "#0c2238";

    private static readonly Layer _line = Mark.Line(Column.Copy([0, 10]), Column.Copy([5, 5])).WithTitle("Readings");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PlotTheme.Light, "#ffffff")]
    [InlineData(PlotTheme.Dark, "#1a1f28")]
    public void ATransparentPageLeavesOutTheFillsOfThePageAndNothingElse(PlotTheme theme, string color)
    {
        var single = Figure.Single(Panel.Create(_line)).WithTheme(theme);
        var grid = Figure.Grid(1, 2, Panel.Create(_line), Panel.Create(_line)).WithTheme(theme);

        // A grid fills the page and then each cell.
        foreach (var (figure, fills) in new[] { (single, 1), (grid, 3) })
        {
            var painted = Read(figure);
            var pages = painted.Descendants().Where(element => element.Attribute("fill")?.Value == color).ToArray();
            Assert.Equal(fills, pages.Length);
            foreach (var page in pages)
            {
                page.Remove();
            }

            Assert.Equal(painted.ToString(), Read(figure.WithBackground(Colors.Transparent)).ToString());
        }
    }

    [Fact]
    public void ATransparentPageHasClearPixels()
    {
        var figure = Figure.Single(Panel.Create(_line)).WithBackground(Colors.Transparent);
        using var bitmap = figure.ToBitmap(cancellationToken: Token);

        Assert.Equal(default, Read(bitmap, 1, 1));
        Assert.Equal(default, Read(bitmap, 638, 478));

        // The line is two units wide, so it covers the whole pixel that its middle is in.
        var panel = figure.Layout(Token).Panels[0];
        Assert.Equal(byte.MaxValue, Read(bitmap, (int)panel.X!.ToPosition(5), (int)panel.Y!.ToPosition(5)).A);
    }

    [Theory]
    [InlineData(255)]
    [InlineData(51)]
    public void APageColorCoversTheWholePageOnce(byte alpha)
    {
        var color = new Rgba32(200, 100, 0, alpha);
        var panel = Panel.Create(_line);
        using var single = Figure.Single(panel).WithBackground(color).ToBitmap(cancellationToken: Token);
        using var grid = Figure.Grid(1, 2, panel, null).WithTitle("Pilot").WithBackground(color).ToBitmap(cancellationToken: Token);

        Assert.Equal(color, Read(single, 1, 1));

        // The margin of the panel, the strip of the title, the space between the cells and the blank cell. Two coats of the
        // translucent color would have an alpha of 92.
        Assert.All([(1, 478), (1, 1), (320, 240), (480, 240)], place => Assert.Equal(color, Read(grid, place.Item1, place.Item2)));
    }

    // The expected mixtures are a fifth of the page color and four fifths of white or of the dark page.
    [Theory]
    [InlineData(PlotTheme.Light, 200, 100, 0, 255, 200, 100, 0)]
    [InlineData(PlotTheme.Light, 200, 100, 0, 0, 255, 255, 255)]
    [InlineData(PlotTheme.Dark, 200, 100, 0, 0, 26, 31, 40)]
    [InlineData(PlotTheme.Light, 200, 100, 0, 51, 244, 224, 204)]
    [InlineData(PlotTheme.Dark, 126, 131, 140, 51, 46, 51, 60)]
    public void AnOpaqueOutlineInThePageColorSeparatesAMarkerFromItsLine(
        PlotTheme theme, byte red, byte green, byte blue, byte alpha, byte outlineRed, byte outlineGreen, byte outlineBlue)
    {
        const int PixelsPerUnit = 4;
        var axis = Axis.Linear(new Range<int>(0, 10));
        var points = Mark.Points(Column.Copy([5]), Column.Copy([5])).WithTitle("Readings");
        var figure = Figure.Single(Panel.Create(_line, points).WithX(axis).WithY(axis)).WithTheme(theme)
            .WithBackground(new(red, green, blue, alpha));
        var layout = figure.Layout(new(100, 100), Figure.DefaultTextStyle(4), CultureInfo.InvariantCulture, Token);
        using var bitmap = layout.ToBitmap(PixelsPerUnit, Token);
        var (x, y) = (layout.Panels[0].X!.ToPosition(5), layout.Panels[0].Y!.ToPosition(5));

        // The disc ends three units from its center, and its outline 1.5 units further on.
        var outline = new Rgba32(outlineRed, outlineGreen, outlineBlue, 255);
        Assert.Equal(outline, Read(bitmap, (int)((x + 3.2) * PixelsPerUnit), (int)(y * PixelsPerUnit)));
        Assert.Equal(outline, Read(bitmap, (int)((x + 4.2) * PixelsPerUnit), (int)(y * PixelsPerUnit)));
        Assert.NotEqual(outline, Read(bitmap, (int)((x + 4.8) * PixelsPerUnit), (int)(y * PixelsPerUnit)));
    }

    [Fact]
    public void EveryMarkThatUsesTheBackgroundTakesThePageColor()
    {
        Layer[] layers =
        [
            Mark.Points(Column.Copy([1, 2]), Column.Copy([3, 4])).WithTitle("Points"),
            Mark.Histogram([0.5, 1.5], Bins.Edges<double>([0, 1, 2]), HistogramScale.Count),
            Mark.BoxPlot([1.0, 2, 3, 4, 50]),
            Mark.Violin([1.0, 2, 3, 4, 5]),
        ];
        Assert.All(layers, layer =>
        {
            var figure = Figure.Single(Panel.Create(layer));
            Assert.True(Count(figure, "#ffffff") > 1);

            var moved = figure.WithBackground(new(12, 34, 56, 255));
            Assert.Equal(0, Count(moved, "#ffffff"));
            Assert.Equal(Count(figure, "#ffffff"), Count(moved, Navy));
        });

        static int Count(Figure figure, string color) => Read(figure).Descendants().Attributes().Count(attribute => attribute.Value == color);
    }

    [Fact]
    public void ThePageColorOfTheThemeDrawsTheSameFigureAsNoChoice()
    {
        var panel = Panel.Create(_line, Mark.Points(Column.Copy([5]), Column.Copy([5])).WithTitle("Readings"));
        foreach (var figure in new[] { Figure.Single(panel), Figure.Grid(1, 2, panel, panel) })
        {
            Assert.Equal(Write(figure), Write(figure.WithBackground(Colors.White)));
            Assert.Equal(Write(figure.WithTheme(PlotTheme.Dark)), Write(figure.WithTheme(PlotTheme.Dark).WithBackground(new(26, 31, 40, 255))));
        }
    }

    [Fact]
    public void AnotherChangeKeepsTheBackgroundAndTheHiddenLegend()
    {
        var panel = Panel.Create(_line.WithKey("line"));
        var grid = Figure.Grid(1, 2, panel, panel);
        Assert.Equal(
            Change(grid).WithBackground(Colors.Navy).WithLegend(false),
            Change(grid.WithBackground(Colors.Navy).WithLegend(false)));

        static Figure Change(Figure figure) => figure.WithTitle("Pilot").WithDescription("Two sites.").WithTheme(PlotTheme.Dark)
            .WithSharedX().WithSharedY().WithSharedLegend().ReplaceLayer("panel-2", "line", _line.WithOpacity(0.5));
    }

    private static string Write(Figure figure) => SvgFile.Write(figure.Layout(Token).Picture);

    private static XElement Read(Figure figure) => XDocument.Parse(Write(figure)).Root!;

    private static Rgba32 Read(RasterBitmap bitmap, int x, int y)
    {
        var pixel = bitmap.GetRowSpan(y).Slice(4 * x, 4);
        return new(pixel[0], pixel[1], pixel[2], pixel[3]);
    }
}
