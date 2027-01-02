// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Tests;

public class MarkerTests
{
    private const int StyleCount = 6;
    private const int PixelsPerUnit = 8;

    // Fixed limits put the point at (5, 5) in the middle.
    private static readonly Axis _axis = Axis.Linear(new Range<int>(0, 10));

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void EachDefaultMarkerHasTheVisibleAreaOfTheDisc(PlotTheme theme)
    {
        // The disc has a radius of three units.
        var disc = MeasureAreas(0, titled: false, theme).Mark;
        Assert.Equal(9 * Math.PI, disc, 0.05 * 9 * Math.PI);

        for (var place = 0; place < StyleCount; place++)
        {
            // Only a titled layer takes a default marker other than the disc, so set the marker of the untitled one.
            var untitled = MeasureAreas(0, titled: false, theme, points => points.WithMarker((MarkerShape)place)).Mark;
            var (titled, sample) = MeasureAreas(place, titled: true, theme);
            Assert.All([untitled, titled, sample], area => Assert.Equal(disc, area, 0.05 * disc));
        }
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(1.9)]
    [InlineData(3)]
    [InlineData(10)]
    [InlineData(16)]
    public void EachMarkerHasTheAreaOfADiscOfItsDiameter(double diameter)
    {
        var expected = Math.PI * diameter * diameter / 4;
        foreach (var shape in Enum.GetValues<MarkerShape>())
        {
            Layer Set(Layer points) => points.WithMarker(shape).WithMarkerSize(diameter);
            var untitled = MeasureAreas(0, titled: false, PlotTheme.Light, Set).Mark;
            var (titled, sample) = MeasureAreas(0, titled: true, PlotTheme.Light, Set);
            Assert.All([untitled, titled, sample], area => Assert.Equal(expected, area, 0.05 * expected));
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(16)]
    public void DashesShowBesideAMarkerInALegendSample(double diameter)
    {
        foreach (var shape in Enum.GetValues<MarkerShape>())
        {
            var looks = Enum.GetValues<LineDashes>().Select(dashes =>
            {
                var line = Mark.Line(Column.Copy([0, 10]), Column.Copy([5, 5])).WithTitle("Group").WithDashes(dashes);
                var points = Mark.Points(Column.Copy([5]), Column.Copy([5])).WithTitle("Group").WithMarker(shape).WithMarkerSize(diameter);
                return ReadInk(Panel.Create(line, points));
            }).ToArray();

            // A solid line shows on each side of the marker. Dashes also have a gap that is not beside the marker.
            Assert.Equal(3, looks[0].Count);
            if (diameter > Marker.DefaultDiameter)
            {
                // Half of the usual 24 units show on each side, so a large marker cannot hide the line itself.
                Assert.All([looks[0][0], looks[0][2]], run => Assert.True(run.End - run.Start >= 12 * PixelsPerUnit));
            }

            Assert.All(looks[1..], look => Assert.True(look.Count > 3));
            Assert.Equal(6, looks.Select(look => string.Join(' ', look)).Distinct().Count());
        }

        // Finds where the ink starts and ends along the middle of the sample, from left to right.
        static List<(int Start, int End)> ReadInk(Panel panel)
        {
            var layout = Draw(panel, PlotTheme.Light);
            using var bitmap = layout.ToBitmap(PixelsPerUnit, TestContext.Current.CancellationToken);
            var label = layout.Labels.Single(label => label.Role == LabelRole.Legend).Box;
            var runs = new List<(int Start, int End)>();
            var start = -1;
            for (var x = 0; x < (int)(label.X * PixelsPerUnit); x++)
            {
                var ink = Read(bitmap, new((x + 0.5) / PixelsPerUnit, label.Y + (label.Height / 2))) != Colors.White;
                if (ink && start < 0)
                {
                    start = x;
                }
                else if (!ink && start >= 0)
                {
                    runs.Add((start, x));
                    start = -1;
                }
            }

            Assert.Equal(-1, start);
            return runs;
        }
    }

    [Theory]
    [InlineData(MarkerShape.Disc)]
    [InlineData(MarkerShape.Triangle)]
    [InlineData(MarkerShape.InvertedTriangle)]
    public void ALargeMarkerFitsOnThePageAtEveryLimit(MarkerShape shape)
    {
        // Without ticks and titles, nothing else keeps the plot area away from the edges.
        var axis = Axis.Linear(new Range<int>(0, 10)).WithTicks<int>([]);
        var points = Mark.Points(Column.Copy([0, 10]), Column.Copy([0, 10])).WithMarker(shape).WithMarkerSize(16);
        var panel = Panel.Create(points).WithX(axis).WithY(axis);
        var small = Panel.Create(points.WithMarkerSize(6)).WithX(axis).WithY(axis);
        var reach = Marker.Create(shape, 16).Reach + Marker.OutlineWidth;

        Assert.All(FindRoom(Figure.Single(panel)), room => Assert.True(room >= reach));
        Assert.All(FindRoom(Figure.Single(small)), room => Assert.Equal(8, room, 1e-9));

        // Each cell of a grid cuts off what leaves it. Panels with common axes stay in line.
        var grid = Figure.Grid(1, 2, panel, small);
        Assert.All(FindRoom(grid).Take(4), room => Assert.True(room >= reach));
        Assert.Equal(FindRoom(grid), FindRoom(grid.WithSharedX(AxisSharing.Column)));
        var shared = FindRoom(grid.WithSharedX().WithSharedY());
        Assert.All(shared, room => Assert.True(room >= reach));
        Assert.Equal(shared[..4], shared[4..]);

        static double[] FindRoom(Figure figure)
        {
            var layout = FigureLayout.Create(
                figure.Prepare(), new(200, 100), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken);
            Assert.Empty(diagnostics);
            Assert.NotNull(layout);
            return [.. layout.Panels.SelectMany(panel => new[]
            {
                panel.PlotArea.X - panel.Bounds.X, panel.PlotArea.Y - panel.Bounds.Y,
                panel.Bounds.Right - panel.PlotArea.Right, panel.Bounds.Bottom - panel.PlotArea.Bottom,
            }.Select(room => Math.Round(room, 9)))];
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALargeMarkerLeavesIndependentAxesInOtherPanelsAlone(bool shareX)
    {
        var axis = Axis.Linear(new Range<int>(0, 10)).WithTicks<int>([]);
        var points = Mark.Points(Column.Copy([0, 10]), Column.Copy([0, 10])).WithMarker(MarkerShape.Diamond).WithMarkerSize(16);
        var large = Panel.Create(points).WithX(axis).WithY(axis);
        var small = Panel.Create().WithX(axis).WithY(axis);
        var titled = axis.WithTitle("Day");
        var grid = shareX
            ? Figure.Grid(1, 2, large, small.WithX(titled)).WithSharedX()
            : Figure.Grid(2, 1, large, small.WithY(titled)).WithSharedY();

        // Two margins of eight and a title strip of fourteen leave two units along the independent axis.
        var size = shareX ? new SizeD(200, 32) : new SizeD(32, 200);
        var layout = FigureLayout.Create(grid.Prepare(TestContext.Current.CancellationToken), size, new FixedTextMeasurer(), out var faults, TestContext.Current.CancellationToken);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        var (first, second) = (layout.Panels[0].PlotArea, layout.Panels[1].PlotArea);
        Assert.Equal(2, shareX ? second.Height : second.Width);
        Assert.Equal(shareX ? first.Width : first.Height, shareX ? second.Width : second.Height);
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(1e-200)]
    [InlineData(1e-9)]
    public void ATinyMarkerDraws(double diameter)
    {
        foreach (var shape in Enum.GetValues<MarkerShape>())
        {
            var points = Mark.Points(Column.Copy([5]), Column.Copy([5])).WithTitle("Group").WithMarker(shape).WithMarkerSize(diameter);
            using var bitmap = Draw(Panel.Create(points), PlotTheme.Light).ToBitmap(1, TestContext.Current.CancellationToken);
            Assert.Equal(100, bitmap.Width);
        }
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void AnOutlineSeparatesAMarkerFromALineOfItsOwnColor(PlotTheme theme)
    {
        var line = Mark.Line(Column.Copy([0, 10]), Column.Copy([5, 5])).WithTitle("Readings");
        var points = Mark.Points(Column.Copy([5]), Column.Copy([5])).WithTitle("Readings");
        var layout = Draw(Panel.Create(line, points), theme);
        using var bitmap = layout.ToBitmap(PixelsPerUnit, TestContext.Current.CancellationToken);
        var center = CenterOf(layout);

        // The disc ends three units from its center, and its outline 1.5 units further on.
        var color = Pixel(0);
        Assert.Equal(color, Pixel(2.8));
        Assert.Equal(PanelPainter.Background(theme), Pixel(3.2));
        Assert.Equal(PanelPainter.Background(theme), Pixel(4.3));
        Assert.Equal(color, Pixel(4.7));

        Rgba32 Pixel(double right) => Read(bitmap, new(center.X + right, center.Y));
    }

    private static (double Mark, double Sample) MeasureAreas(int place, bool titled, PlotTheme theme, Func<Layer, Layer>? set = null)
    {
        var points = Mark.Points(Column.Copy([5]), Column.Copy([5]));
        points = set?.Invoke(points) ?? points;
        var layout = titled
            ? Draw(SeriesPlace.Prepare(place, points, legend: true, theme: theme, axis: _axis))
            : Draw(Panel.Create(points), theme);
        using var bitmap = layout.ToBitmap(PixelsPerUnit, TestContext.Current.CancellationToken);

        // The sample is 24 units wide, and starts eight units from the edge of the page.
        var label = layout.Labels.SingleOrDefault(label => label.Role == LabelRole.Legend);
        return (
            Measure(bitmap, CenterOf(layout), theme),
            label is null ? 0 : Measure(bitmap, new(20, label.Box.Y + (label.Box.Height / 2)), theme));
    }

    /// <summary>Adds up how far each pixel around a marker is from the background, as a share of the color at its center.</summary>
    private static double Measure(RasterBitmap bitmap, PointD center, PlotTheme theme)
    {
        const int Reach = 12 * PixelsPerUnit;
        var background = PanelPainter.Background(theme);
        var full = Difference(Read(bitmap, center));
        var total = 0.0;
        for (var y = -Reach; y < Reach; y++)
        {
            for (var x = -Reach; x < Reach; x++)
            {
                var part = Difference(Read(bitmap, new(center.X + ((double)x / PixelsPerUnit), center.Y + ((double)y / PixelsPerUnit))));
                total += ((part.R * full.R) + (part.G * full.G) + (part.B * full.B))
                    / (double)((full.R * full.R) + (full.G * full.G) + (full.B * full.B));
            }
        }

        return total / (PixelsPerUnit * PixelsPerUnit);

        (int R, int G, int B) Difference(Rgba32 color)
        {
            return (color.R - background.R, color.G - background.G, color.B - background.B);
        }
    }

    private static Rgba32 Read(RasterBitmap bitmap, PointD place)
    {
        var pixel = bitmap.GetRowSpan((int)(place.Y * PixelsPerUnit)).Slice(4 * (int)(place.X * PixelsPerUnit), 4);
        return new(pixel[0], pixel[1], pixel[2], pixel[3]);
    }

    private static PointD CenterOf(PlotLayout layout)
    {
        var area = layout.Panels[0].PlotArea;
        return new(area.X + (area.Width / 2), area.Y + (area.Height / 2));
    }

    private static PlotLayout Draw(Panel panel, PlotTheme theme) =>
        Draw(Figure.Single(panel.WithX(_axis).WithY(_axis)).WithTheme(theme).Prepare());

    private static PlotLayout Draw(PreparedFigure figure)
    {
        var layout = FigureLayout.Create(
            figure, new(100, 100), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken);
        Assert.Empty(diagnostics);
        Assert.NotNull(layout);
        return layout;
    }
}
