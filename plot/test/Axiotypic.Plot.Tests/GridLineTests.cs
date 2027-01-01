// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;

namespace Axiotypic.Plot.Tests;

public class GridLineTests
{
    private const int PixelsPerUnit = 2;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, int, int> Panels => new()
    {
        { "sparse automatic", 3, 3 },
        { "categories", 3, 0 },
        { "reversed logarithm", 3, 0 },
        { "literal labels", 2, 3 },
        { "empty with limits", 2, 2 },
        { "hidden ticks", 0, 3 },
        { "no limits", 0, 0 },
    };

    [Theory]
    [MemberData(nameof(Panels))]
    public void EachLineContinuesATickAcrossThePlotArea(string name, int columns, int rows)
    {
        // On a small page the automatic ticks of both axes are at 0, 5 and 10.
        var layout = Layout(Figure.Single(Example(name)), name == "sparse automatic" ? new(90, 60) : new(1200, 800));
        var area = layout.Panels[0].PlotArea;
        var (vertical, horizontal) = Ticks(layout);
        var lines = Lines(layout);

        // Each tick has one line. An axis without lines can still have ticks.
        var across = lines.Where(line => line[0].X == line[1].X).Select(line => line[0].X).Order().ToArray();
        var up = lines.Where(line => line[0].Y == line[1].Y).Select(line => line[0].Y).Order().ToArray();
        Assert.Equal((columns, rows), (across.Length, up.Length));
        Assert.Equal(columns + rows, lines.Length);
        Assert.Equal(columns == 0 ? [] : vertical.Order(), across);
        Assert.Equal(rows == 0 ? [] : horizontal.Order(), up);
        foreach (var line in lines)
        {
            if (line[0].X == line[1].X)
            {
                FixedTextLayout.CheckSegment(line, new(line[0].X, area.Y), new(line[0].X, area.Bottom));
            }
            else
            {
                FixedTextLayout.CheckSegment(line, new(area.X, line[0].Y), new(area.Right, line[0].Y));
            }
        }
    }

    [Fact]
    public void LinesPassThroughCategoryCentersAndDecades()
    {
        var categories = Layout(Figure.Single(Example("categories")));
        var area = categories.Panels[0].PlotArea;
        Check([1 / 6.0, 3 / 6.0, 5 / 6.0], categories);

        // The limits are 1 and 1,000 and the axis is reversed. The ticks at 100, 10 and 1 are thirds of the way across.
        var logarithm = Layout(Figure.Single(Example("reversed logarithm")));
        area = logarithm.Panels[0].PlotArea;
        Check([1 / 3.0, 2 / 3.0, 1], logarithm);

        void Check(double[] shares, PlotLayout layout)
        {
            var positions = Lines(layout).Select(line => line[0].X).Order().ToArray();
            Assert.Equal(shares.Length, positions.Length);
            Assert.All(shares.Zip(positions), pair => Assert.Equal(area.X + (pair.First * area.Width), pair.Second, 0.001));
        }
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void NoLineReachesAMarginOrTheAxes(PlotTheme theme)
    {
        // Ticks at both ends of each axis put lines on all four sides of the plot area.
        var axis = Axis.Linear(new Range<int>(0, 10)).WithTicks([0, 5, 10]);
        var panel = Plots.Points([-1], [-1]);
        var plain = Layout(Figure.Single(panel.WithX(axis).WithY(axis)).WithTheme(theme));
        var lined = Layout(Figure.Single(panel.WithX(axis.WithGridLines()).WithY(axis.WithGridLines())).WithTheme(theme));
        using var before = plain.ToBitmap(PixelsPerUnit, Token);
        using var after = lined.ToBitmap(PixelsPerUnit, Token);
        var area = plain.Panels[0].PlotArea;
        Assert.Equal(area, lined.Panels[0].PlotArea);

        // Half the width of an axis is inside the plot area. The page puts its edges between pixels.
        var (left, top) = ((area.X + 0.5) * PixelsPerUnit, area.Y * PixelsPerUnit);
        var (right, bottom) = (area.Right * PixelsPerUnit, (area.Bottom - 0.5) * PixelsPerUnit);
        Assert.All([left, top, right, bottom], edge => Assert.Equal(Math.Round(edge), edge));
        var changed = 0;
        for (var y = 0; y < before.Height; y++)
        {
            var first = before.GetRowSpan(y);
            var second = after.GetRowSpan(y);
            for (var x = 0; x < before.Width; x++)
            {
                if (!first.Slice(4 * x, 4).SequenceEqual(second.Slice(4 * x, 4)))
                {
                    changed++;
                    Assert.True(x >= left && x < right && y >= top && y < bottom, $"The grid changed the pixel ({x}, {y}).");
                }
            }
        }

        // Each middle line is two pixels wide. The lines at the upper limits are cut to one. They cross at four places.
        var (width, height) = ((int)(right - left), (int)(bottom - top));
        Assert.Equal((3 * width) + (3 * height) - 9, changed);
    }

    [Fact]
    public void OnePanelOfASharedGridCanHaveLines()
    {
        var plain = Shared(axis => axis);
        var lined = Shared(axis => axis.WithGridLines());
        var (before, after) = (plain.Prepare(Token), lined.Prepare(Token));
        Assert.Equal(before.Summary, after.Summary);
        Assert.Equal(TableEmitter.Write(before), TableEmitter.Write(after));

        var (first, second) = (FixedTextLayout.Create(before), FixedTextLayout.Create(after));
        Assert.Equal<PlacedLabel>(first.Labels, second.Labels);
        Assert.Equal(first.Panels.Select(panel => panel.PlotArea), second.Panels.Select(panel => panel.PlotArea));

        // The lines are all in the left panel. Without them, the two pages are the same.
        var page = Read(second);
        var grid = FindGrid(page);
        Assert.Same(page.Root!.Elements().First(element => element.Name.LocalName == "g" && element.Attribute("clip-path") is not null), grid.Parent);
        Remove(grid);
        Assert.Equal(Normalize(Read(first)), Normalize(page));

        static Figure Shared(Func<Axis, Axis> change)
        {
            var line = Mark.Line(Column.Copy([0, 2]), Column.Copy([12, 16])).WithKey("sensor").WithTitle("Temperature");
            var other = Mark.Line(Column.Copy([1, 4]), Column.Copy([10, 18])).WithKey("sensor").WithTitle("Temperature");
            var axis = change(Axis.Linear());
            return Figure.Grid(1, 2, Panel.Create(line).WithX(axis).WithY(axis), Panel.Create(other))
                .WithSharedX().WithSharedY().WithSharedLegend();
        }
    }

    [Theory]
    [InlineData(PlotTheme.Light, "#000000")]
    [InlineData(PlotTheme.Dark, "#ffffff")]
    public void TheZeroRuleOfAResidualPlotLiesAboveTheGrid(PlotTheme theme, string ink)
    {
        var axis = Axis.Linear(new Range<int>(-12, 12)).WithTicks([-10, 0, 10]);
        var panel = Plots.Residuals([1, 3, 21], [9, -10, 1]);
        var plain = Layout(Figure.Single(panel.WithY(axis)).WithTheme(theme));
        var lined = Layout(Figure.Single(panel.WithY(axis.WithGridLines())).WithTheme(theme));

        // The plot area runs from 12 down to -12, so the ticks are 2, 12 and 22 of 24 parts below the top.
        var area = lined.Panels[0].PlotArea;
        var heights = Lines(lined).Select(line => line[0].Y).Order().ToArray();
        Assert.Equal(3, heights.Length);
        Assert.Equal(area.Y + (2 * area.Height / 24), heights[0], 0.001);
        Assert.Equal(area.Y + (12 * area.Height / 24), heights[1], 0.001);
        Assert.Equal(area.Y + (22 * area.Height / 24), heights[2], 0.001);

        // The page comes first, then the grid, the axes and the rule.
        var marks = Read(lined).Root!.Elements().Where(element => element.Name.LocalName is "path" or "g").ToArray();
        var grid = Array.FindIndex(marks, IsGrid);
        Assert.Equal(1, grid);
        Assert.Equal((ink, "0.165", "1"), Look(marks[grid].Elements().Single()));
        Assert.Equal((ink, null, "1"), Look(marks[grid + 1]));
        Assert.Equal((ink, "0.502", "2"), Look(marks[grid + 2]));

        // There is no legend, and nothing else differs from the page without lines.
        Assert.DoesNotContain(lined.Labels, label => label.Role == LabelRole.Legend);
        Assert.Equal<PlacedLabel>(plain.Labels, lined.Labels);
        var page = Read(lined);
        Remove(FindGrid(page));
        Assert.Equal(Normalize(Read(plain)), Normalize(page));

        static (string? Color, string? Opacity, string? Width) Look(XElement mark) =>
            (mark.Attribute("stroke")?.Value, mark.Attribute("stroke-opacity")?.Value, mark.Attribute("stroke-width")?.Value);
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void BothLanguagesGiveOnePngFromOneLayout(PlotTheme theme)
    {
        var y = Axis.Linear(new Range<int>(-12, 12)).WithTitle("Residual").WithTicks([-10, 0, 10], ["−10", "0", "10"]);
        var plain = Draw(y);
        var lined = Draw(y.WithGridLines());
        var layout = lined.Layout(Token);
        var expected = Write(output => layout.WritePng(output, PixelsPerUnit, Token));

        Assert.Equal(expected, Write(output => lined.WritePng(output, PixelsPerUnit, Token)));
        Assert.Equal(expected, Write(output => Gallery.residuals().WithTheme(theme).WritePng(output, PixelsPerUnit, Token)));
        Assert.NotEqual(expected, Write(output => plain.WritePng(output, PixelsPerUnit, Token)));

        Figure Draw(Axis axis) => Figure.Single(Plots.Residuals([1, 3, 21], [9, -10, 1]).WithY(axis))
            .WithTitle("Residuals against fitted values").WithTheme(theme);

        static byte[] Write(Action<Stream> write)
        {
            using var output = new MemoryStream();
            write(output);
            return output.ToArray();
        }
    }

    [Fact]
    public void OtherSettingsKeepTheLinesAndTheLinesKeepThem()
    {
        var axis = Axis.Linear().WithGridLines();
        Assert.NotEqual(Axis.Linear(), axis);
        Assert.NotEqual(Axis.Linear().GetHashCode(), axis.GetHashCode());
        Assert.Equal(Axis.Linear(), axis.WithGridLines(false));
        Assert.Equal(axis, axis.WithGridLines());

        AssertSame(value => value.WithTitle("Dose"));
        AssertSame(value => value.WithMargin(0.1));
        AssertSame(value => value.Reverse());
        AssertSame(value => value.WithTicks([1, 2]));
        AssertSame(value => value.WithTicks([1, 2], ["a", "b"]));
        AssertSame(value => value.WithUtcTicks([DateTimeOffset.UnixEpoch]));
        AssertSame(value => value.WithUtcTicks([DateTimeOffset.UnixEpoch], ["epoch"]));
        AssertSame(value => value.WithTicks([1, 2]).WithAutomaticTicks());

        static void AssertSame(Func<Axis, Axis> change)
        {
            var expected = change(Axis.Linear()).WithGridLines();
            Assert.Equal(expected, change(Axis.Linear().WithGridLines()));
            Assert.NotEqual(expected, change(Axis.Linear()));
        }
    }

    [Fact]
    public void HiddenLinesLeaveTheFileAsItWas()
    {
        // MarginTests checks the bytes of the same figures against digests from before this setting.
        var never = UnchangedFigures.Automatic(axis => axis.WithMargin(0));
        var hidden = UnchangedFigures.Automatic(axis => axis.WithMargin(0).WithGridLines().WithGridLines(false));
        Assert.All(never.Zip(hidden), pair => Assert.Equal(Write(pair.First.Figure), Write(pair.Second.Figure)));

        static byte[] Write(Figure figure)
        {
            using var output = new MemoryStream();
            figure.WriteSvg(output);
            return output.ToArray();
        }
    }

    private static Panel Example(string name)
    {
        var points = Plots.Points([1, 2, 3], [2, 4, 3]);
        var axis = Axis.Linear(new Range<int>(0, 10)).WithGridLines();
        return name switch
        {
            "sparse automatic" => points.WithX(axis).WithY(axis),
            "categories" => Plots.Bars(["A", "B", "C"], [3, 5, 4]).WithX(Axis.Category().WithGridLines()),
            "reversed logarithm" => Plots.Points([1, 10, 100], [1, 2, 3])
                .WithX(Axis.Log10(new Range<int>(1, 1000)).WithTicks([1, 10, 100]).Reverse().WithGridLines()),
            "literal labels" => points.WithX(axis.WithTicks([2, 8], ["low", "high"])).WithY(axis.WithTicks([1, 2, 3], ["a", "b", "c"])),
            "empty with limits" => Plots.Points(Array.Empty<int>(), Array.Empty<int>())
                .WithX(axis.WithTicks([0, 10])).WithY(axis.WithTicks([0, 10])),
            "hidden ticks" => points.WithX(axis.WithTicks<int>([])).WithY(axis.WithTicks([0, 5, 10])),
            _ => Plots.Points(Array.Empty<int>(), Array.Empty<int>())
                .WithX(Axis.Linear().WithGridLines()).WithY(Axis.Linear().WithGridLines()),
        };
    }

    private static PlotLayout Layout(Figure figure, SizeD? size = null)
    {
        var layout = FigureLayout.Create(
            figure.Prepare(), size ?? new(1200, 800), new FixedTextMeasurer(), out var diagnostics, Token);
        Assert.Empty(diagnostics);
        Assert.NotNull(layout);
        return layout;
    }

    private static XDocument Read(PlotLayout layout) => XDocument.Parse(SvgFile.Write(layout.Picture));

    private static XElement FindGrid(XDocument page) => Assert.Single(page.Descendants(), IsGrid);

    // Nothing else is a clipped group around one translucent path.
    private static bool IsGrid(XElement element) =>
        element.Attribute("clip-path") is not null && element.Elements().Count() == 1
        && element.Elements().Single().Attribute("stroke-opacity")?.Value == "0.165";

    private static PointD[][] Lines(PlotLayout layout)
    {
        var grid = Read(layout).Descendants().SingleOrDefault(IsGrid);
        return grid is null ? [] : [.. ReadPath(grid.Elements().Single())];
    }

    /// <summary>Reads the ends of the ticks that touch each axis.</summary>
    private static (double[] Vertical, double[] Horizontal) Ticks(PlotLayout layout)
    {
        // The first three points are the two axes.
        var parts = ReadPath(Read(layout).Root!.Elements().First(
            element => element.Attribute("stroke") is not null && element.Attribute("stroke-width")?.Value == "1")).Skip(1).ToArray();
        return (
            [.. parts.Where(part => part[0].X == part[1].X).Select(part => part[0].X)],
            [.. parts.Where(part => part[0].Y == part[1].Y).Select(part => part[0].Y)]);
    }

    private static IEnumerable<PointD[]> ReadPath(XElement path) =>
        path.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries).Select(SvgFile.ReadPart);

    /// <summary>Removes the lines from a page, with the definition of their clip.</summary>
    private static void Remove(XElement grid)
    {
        var id = grid.Attribute("clip-path")!.Value["url(#".Length..^1];
        grid.Document!.Descendants().Single(element => element.Attribute("id")?.Value == id).Remove();
        grid.Remove();
    }

    // Clips are numbered in the order of their use, so a clip more changes the names of the others.
    private static string Normalize(XDocument page) => Regex.Replace(page.ToString(), "clip[0-9]+", "clip", RegexOptions.CultureInvariant);
}
