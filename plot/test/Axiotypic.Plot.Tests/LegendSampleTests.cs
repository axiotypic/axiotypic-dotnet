// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Tests;

/// <summary>Compares legend samples as a reader sees them, in pixels.</summary>
public class LegendSampleTests
{
    private const int PixelsPerUnit = 8;

    private static readonly Column<int> _x = Column.Copy([0, 4]);
    private static readonly Column<int> _y = Column.Copy([1, 3]);

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(4, 1)]
    [InlineData(8, 1)]
    [InlineData(8, 0.3)]
    public void EveryPairOfDashesDiffersBesideAMarkerAndOverAFill(double width, double opacity)
    {
        foreach (var fill in new[] { "none", "band", "plain", "pattern" })
        {
            foreach (var diameter in new double?[] { null, 6, 16 })
            {
                CheckPairs(width, opacity, fill, diameter);
            }
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public void EveryPairOfPatternsDiffersBesideALine(double width)
    {
        var samples = Enum.GetValues<FillPattern>()
            .Select(pattern => Draw(FindEntry(LineDashes.Solid, width, 1, "pattern", null, pattern), PanelPainter.SampleWidth)).ToArray();
        for (var i = 0; i < samples.Length; i++)
        {
            for (var j = i + 1; j < samples.Length; j++)
            {
                Assert.True(CountDifferences(samples[i], samples[j]) >= PixelsPerUnit * PixelsPerUnit);
            }
        }
    }

    private static void CheckPairs(double width, double opacity, string fill, double? diameter)
    {
        var drawings = new Dictionary<(int Entry, double Column), byte[]>();
        var entries = Enum.GetValues<LineDashes>().Select(dashes => FindEntry(dashes, width, opacity, fill, diameter)).ToArray();
        for (var i = 0; i < entries.Length; i++)
        {
            for (var j = i + 1; j < entries.Length; j++)
            {
                // Another entry of the legend can widen the sample, and move the marker along the dashes.
                foreach (var extra in new[] { 0, 7 })
                {
                    var column = Math.Max(entries[i].MinimumWidth, entries[j].MinimumWidth) + extra;
                    var differences = CountDifferences(Find(i, column), Find(j, column));

                    // One square unit is a clear difference for a thin line, and rounding cannot give it.
                    Assert.True(
                        differences >= PixelsPerUnit * PixelsPerUnit,
                        $"{(LineDashes)i} and {(LineDashes)j}: {differences} pixels, width {width}, opacity {opacity}, {fill}, marker {diameter}, column {column}.");
                }
            }
        }

        byte[] Find(int i, double column)
        {
            if (!drawings.TryGetValue((i, column), out var pixels))
            {
                drawings.Add((i, column), pixels = Draw(entries[i], column));
            }

            return pixels;
        }
    }

    private static LegendEntry FindEntry(
        LineDashes dashes, double width, double opacity, string fill, double? diameter, FillPattern pattern = FillPattern.RisingLines)
    {
        var layers = new List<Layer>();
        if (fill != "none")
        {
            layers.Add(fill == "band"
                ? Mark.Band([0, 4], [0, 0], [4, 4])
                : Mark.Rectangles([0], [4], [0], [4]).WithFillPattern(fill == "plain" ? FillPattern.Plain : pattern));
        }

        layers.Add(Mark.Line(_x, _y).WithDashes(dashes).WithLineWidth(width));
        if (diameter is { } size)
        {
            layers.Add(Mark.Points(_x, _y).WithMarkerSize(size));
        }

        var panel = Panel.Create([.. layers.Select(layer => layer.WithTitle("Measured").WithOpacity(opacity))]);
        return Assert.Single(LegendEntry.Group(Figure.Single(panel).Prepare().Panels[0].Layers));
    }

    /// <summary>Counts the pixels that differ enough to see.</summary>
    private static int CountDifferences(byte[] a, byte[] b)
    {
        Assert.Equal(a.Length, b.Length);
        var count = 0;
        for (var i = 0; i < a.Length; i += 4)
        {
            count += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 48 ? 1 : 0;
        }

        return count;
    }

    private static byte[] Draw(LegendEntry entry, double column)
    {
        var size = new SizeD(column + 16, 32);
        var builder = new PictureBuilder(size);
        builder.FillRectangle(new(0, 0, size.Width, size.Height), Colors.White);
        PanelPainter.Sample(builder, entry, PlotTheme.Light, new(8, 9, column, 14));
        using var bitmap = Rasterizer.Render(builder.Build(), PixelsPerUnit, cancellationToken: TestContext.Current.CancellationToken);
        var pixels = new byte[bitmap.Width * bitmap.Height * 4];
        bitmap.CopyPixelsTo(pixels, bitmap.Width * 4);
        return pixels;
    }
}
