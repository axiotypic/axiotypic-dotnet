// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics.Tensors;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks where the labels of a surface are, and what layout reports.</summary>
/// <remarks>The tests work out the outline of the box from the projection in the design, and not with the code of the library.</remarks>
public class SurfaceLayoutTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Page positions have rounding errors far below this. The design asks for four units between labels.
    private const double Tolerance = 1e-6;

    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(640, 480, 30, "Error")]
    [InlineData(480, 640, 30, "Error")]
    [InlineData(640, 480, 75, "Root mean squared error")]
    [InlineData(480, 640, 75, "Root mean squared error")]
    public void TheLabelsAreClearOfEachOtherAndTheBoxAtEveryWholeTurn(double width, double height, double elevation, string title)
    {
        for (var turn = 0; turn < 360; turn++)
        {
            CheckLabels(Bowl(title).WithView(turn, elevation), new(width, height), turn, elevation);
        }
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(30, 30)]
    [InlineData(45, 30)]
    [InlineData(135, 30)]
    [InlineData(-60, 60)]
    public void TheLabelsAreClearOfEachOtherAndTheBox(double turn, double elevation)
    {
        CheckLabels(Bowl("Error").WithView(turn, elevation), new(640, 480), turn, elevation);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(44, true)]
    [InlineData(45, true)]
    [InlineData(46, false)]
    [InlineData(89, false)]
    [InlineData(91, true)]
    [InlineData(0, true)]
    [InlineData(90, true)]
    [InlineData(180, true)]
    [InlineData(270, true)]
    public void TheVerticalAxisMeetsTheFlatterEdgeOrIsOnTheLeft(double turn, bool onTheLeft)
    {
        var layout = Draw(Bowl("Error").WithView(turn, 30), new(640, 480));
        var title = Assert.Single(layout.Labels, label => label.Role == LabelRole.ZTitle);
        Assert.Equal(onTheLeft, title.Box.X < 320);
        Assert.True(title.IsTurned);
    }

    [Fact]
    public void RequestedTicksAllStay()
    {
        double[] ticks = [-2, -1.5, 0, 1, 3];
        var surface = Bowl("Error").WithX(Axis.Linear().WithTicks(ticks));
        var labels = Draw(surface, new(640, 480)).Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text);
        Assert.Equal(["-2", "-1.5", "0", "1", "3"], labels);

        // The first two labels are too close on this page, so the axis has no room.
        var problem = Assert.Single(Fail(surface, new(300, 300)));
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "x"), (problem.Code, problem.Channel));
    }

    [Fact]
    public void AnAxisSeenEndOnHasNoRoom()
    {
        var problem = Assert.Single(Fail(Bowl("Error").WithView(0, 0), new(640, 480)));
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "y"), (problem.Code, problem.Channel));

        problem = Assert.Single(Fail(Bowl("Error").WithView(30, 89), new(640, 480)));
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "z"), (problem.Code, problem.Channel));
    }

    [Theory]
    [InlineData(10, 10, null)]
    [InlineData(40, 40, null)]
    [InlineData(10, 10, "Errors")]
    [InlineData(200, 20, "Errors")]
    public void ATinyPageHasNoRoom(double width, double height, string? title)
    {
        var figure = Figure.Single(Plots.Surface(Error, new(-2, 3), new(-1.5, 1.5), 2, 2)).WithTitle(title ?? "");
        var prepared = figure.Prepare(Token);
        Assert.False(prepared.TryLayout(
            new(width, height), _style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken, out var layout, out var problems));
        Assert.Null(layout);
        Assert.NotEmpty(problems);
        Assert.All(problems, problem => Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, problem.Code));
    }

    [Fact]
    public void TextOfAnySizeIsReportedAndNotThrown()
    {
        foreach (var advance in new[] { 1e300, double.PositiveInfinity, double.NaN })
        {
            var layout = FigureLayout.Create(
                Figure.Single(Plots.Surface(Error, new(-2, 3), new(-1.5, 1.5), 2, 2)).Prepare(Token), new(640, 480), new FixedTextMeasurer(advance),
                out var problems, TestContext.Current.CancellationToken);
            Assert.Null(layout);
            Assert.NotEmpty(problems);
        }
    }

    [Fact]
    public void ACanceledLayoutStops()
    {
        var prepared = Figure.Single(Bowl("Error")).Prepare(Token);
        Assert.Throws<OperationCanceledException>(
            () => prepared.Layout(new(640, 480), _style, CultureInfo.InvariantCulture, new CancellationToken(true)));
    }

    [Fact]
    public void TheTitleIsAboveTheBoxAndItsLabels()
    {
        var layout = Figure.Single(Bowl("Error")).WithTitle("Error by slope and intercept").Prepare(Token)
            .Layout(new(640, 480), _style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
        var title = Assert.Single(layout.Labels, label => label.Role == LabelRole.FigureTitle);
        Assert.Equal(320, title.Box.X + (title.Box.Width / 2), Tolerance);
        Assert.True(ReadGrid(layout).Y >= title.Box.Bottom + 4 - 0.001);
        Assert.All(layout.Labels.Where(label => label != title), label => Assert.True(label.Box.Y >= title.Box.Bottom + 4 - Tolerance));
    }

    [Fact]
    public void LimitsThatCutTheSurfaceGiveOneWarningThatNamesACorner()
    {
        var surface = Bowl("Error", 51, 31).WithZ(Axis.Linear(new Range<double>(0.5, 2.5)).WithTitle("Error"));
        var layout = Draw(surface, new(640, 480));

        // Count by hand with the formula of the surface. Near each corner, 2(a − ½)²/3 + b² must exceed 5.75.
        var outside = Enumerable.Range(0, 51).SelectMany(i => Enumerable.Range(0, 31), (i, j) => Error(-2 + (i / 10.0), -1.5 + (j / 10.0)))
            .Count(value => value > 2.5 + 1e-9);
        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal((PlotDiagnosticCode.OutsideLimits, "z", 0), (warning.Code, warning.Channel, warning.Row));
        Assert.Null(warning.Panel);
        Assert.Contains("at Slope -2 and Intercept -1.5.", warning.Message, StringComparison.Ordinal);
        Assert.Contains($"{outside - 1} other values are outside them.", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 10, 4, 6, 0)]
    [InlineData(1, 10, 4, 6, 3)]
    [InlineData(5, 5, 0, 10, null)]
    [InlineData(0, 10, 0, 10, null)]
    public void TheWarningNamesTheFirstOfThePositionsFarthestOutside(double low, double high, double start, double end, int? expected)
    {
        var surface = Plots.Surface((x, y) => low + ((high - low) * (x + y) / 2), new(0, 1), new(0, 1), 2, 2)
            .WithZ(Axis.Linear(new Range<double>(start, end)));
        var warning = Draw(surface, new(640, 480)).Diagnostics.SingleOrDefault(problem => problem.Code == PlotDiagnosticCode.OutsideLimits);
        Assert.Equal(expected, warning?.Row);
    }

    // Each pair of values is equally far outside: a factor of five on a logarithmic axis, and two roots apart on a square-root one.
    [Theory]
    [InlineData(ScaleKind.Log10, 5, 10, new double[] { 1, 5, 5, 50 }, 0)]
    [InlineData(ScaleKind.Log10, 5, 10, new double[] { 50, 5, 5, 1 }, 0)]
    [InlineData(ScaleKind.Log10, 5, 10, new double[] { 1, 5, 5, 50.00000000000001 }, 3)]
    [InlineData(ScaleKind.Log10, 5, 10, new double[] { 5, 1, 5, 10 }, 1)]
    [InlineData(ScaleKind.SquareRoot, 9, 36, new double[] { 64, 9, 9, 1 }, 0)]
    [InlineData(ScaleKind.SquareRoot, 9, 36, new double[] { 1, 9, 9, 64 }, 0)]
    [InlineData(ScaleKind.SquareRoot, 9, 36, new double[] { 1, 9, 9, 64.00000000000001 }, 3)]
    [InlineData(ScaleKind.SquareRoot, 9, 36, new double[] { 1, 9, 9, 63.99999999999999 }, 0)]
    [InlineData(ScaleKind.SquareRoot, 2, 3, new double[] { 1, 2, 3, 5 }, 3)]
    [InlineData(ScaleKind.Linear, 1, 2, new double[] { 3, 1, 1, 0 }, 0)]
    internal void TiesAreExactOnEveryKindOfAxis(ScaleKind kind, double start, double end, double[] values, int expected)
    {
        var limits = new Range<double>(start, end);
        var axis = kind switch
        {
            ScaleKind.Log10 => Axis.Log10(limits),
            ScaleKind.SquareRoot => Axis.SquareRoot(limits),
            _ => Axis.Linear(limits),
        };
        var surface = Plots.Surface([0, 1], [0, 1], new ReadOnlyTensorSpan<double>(values, [2, 2], [])).WithZ(axis);
        var warning = Assert.Single(Draw(surface, new(640, 480)).Diagnostics);
        Assert.Equal((PlotDiagnosticCode.OutsideLimits, expected), (warning.Code, warning.Row));
    }

    [Fact]
    public void AnotherAxisGivesUpTicksWhenTheCrowdedOnesHaveNoneLeft()
    {
        // The box is flat here, so z has few ticks to give up. Fewer ticks on x leave room for a larger box.
        var surface = Plots.Surface((x, y) => x + y, new(0, 5), new(-2, 3), 2, 2);
        CheckLabels(surface.WithView(30, 75), new(640, 480), 30, 75);

        // Each axis without requested ticks keeps at least two.
        var ticks = Draw(surface.WithView(30, 75), new(640, 480)).Labels.CountBy(label => label.Role).ToDictionary();
        Assert.All([LabelRole.XTick, LabelRole.YTick, LabelRole.ZTick], role => Assert.True(ticks[role] >= 2));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("y")]
    [InlineData("z")]
    public void ATickLabelThatIsTooWideIsReportedWithItsAxis(string channel)
    {
        var axis = Axis.Linear().WithTicks([0, 1], ["start", new string('W', 80)]);
        var surface = Plots.Surface((x, y) => (x + y) / 2, new(0, 1), new(0, 1), 2, 2);
        surface = channel switch
        {
            "x" => surface.WithX(axis),
            "y" => surface.WithY(axis),
            _ => surface.WithZ(axis),
        };
        var problem = Assert.Single(Fail(surface, new(640, 480)));
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, channel), (problem.Code, problem.Channel));
    }

    [Fact]
    public void ALongTitleIsReportedWithItsAxis()
    {
        var title = new string('w', 200);
        foreach (var (channel, surface) in new[]
        {
            ("x", Bowl("Error").WithX(Axis.Linear().WithTitle(title))),
            ("y", Bowl("Error").WithY(Axis.Linear().WithTitle(title))),
            ("z", Bowl(title)),
        })
        {
            var problem = Assert.Single(Fail(surface, new(640, 480)));
            Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, channel), (problem.Code, problem.Channel));
        }
    }

    [Fact]
    public void ALogarithmicReversedAxisHasItsTicksWhereTheSurfaceHasItsValues()
    {
        var surface = Plots.Surface((x, _) => x, new(1, 1000), new(0, 1), 5, 2)
            .WithX(Axis.Log10().Reverse().WithTicks([1, 10, 1000]))
            .WithView(0, 30);
        var layout = Draw(surface, new(640, 480));
        var centers = layout.Labels.Where(label => label.Role == LabelRole.XTick).ToDictionary(label => label.Text, label => label.Box.X + (label.Box.Width / 2));
        Assert.True(centers["1000"] < centers["10"]);

        // In log10, 10 is a third of the way from 1 to 1000.
        Assert.Equal((centers["1"] * 2 / 3) + (centers["1000"] / 3), centers["10"], Tolerance);
    }

    private static double Error(double slope, double intercept) =>
        Math.Sqrt(0.5 + (2 * Math.Pow(slope - 0.5, 2) / 3) + (intercept * intercept));

    // The places of the labels depend on the limits and not on the number of cells, so most tests draw only a few.
    private static SurfacePanel Bowl(string title, int xCount = 3, int yCount = 3) =>
        Plots.Surface(Error, new(-2, 3), new(-1.5, 1.5), xCount, yCount)
        .WithX(Axis.Linear().WithTitle("Slope"))
        .WithY(Axis.Linear().WithTitle("Intercept"))
        .WithZ(Axis.Linear(new Range<double>(0, 3)).WithTitle(title));

    private static PlotLayout Draw(SurfacePanel surface, SizeD size) =>
        Figure.Single(surface).Prepare().Layout(size, _style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);

    private static ImmutableArray<PlotDiagnostic> Fail(SurfacePanel surface, SizeD size) =>
        Assert.Throws<PlotException>(() => Draw(surface, size)).Diagnostics;

    private static void CheckLabels(SurfacePanel surface, SizeD size, double turn, double elevation)
    {
        var layout = Draw(surface, size);
        Assert.Empty(layout.Diagnostics);
        var boxes = layout.Labels.Select(label => label.Box).ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            Assert.True(
                box.X >= 8 - Tolerance && box.Y >= 8 - Tolerance && box.Right <= size.Width - 8 + Tolerance
                    && box.Bottom <= size.Height - 8 + Tolerance,
                $"'{layout.Labels[i].Text}' leaves the page at a turn of {turn}.");
            for (var j = i + 1; j < boxes.Length; j++)
            {
                var other = boxes[j];
                var apart = Math.Max(
                    Math.Max(box.X - other.Right, other.X - box.Right), Math.Max(box.Y - other.Bottom, other.Y - box.Bottom));
                Assert.True(
                    apart >= 4 - Tolerance,
                    $"'{layout.Labels[i].Text}' and '{layout.Labels[j].Text}' are {apart} apart at a turn of {turn}.");
            }
        }

        // The ends of the three axes give the place and the width of the box on the page.
        var outline = FindOutline(layout, turn, elevation);
        for (var i = 0; i < boxes.Length; i++)
        {
            // A tick is 5 long and the gap after it is 4. Positions in an SVG have three decimals.
            var distance = FindDistance(boxes[i], outline);
            Assert.True(distance >= 9 - 0.01, $"'{layout.Labels[i].Text}' is {distance} from the box at a turn of {turn}.");
        }
    }

    /// <summary>Finds the corners of the box on the page from the design's formula and the extent of the drawn box.</summary>
    private static PointD[] FindOutline(PlotLayout layout, double turn, double elevation)
    {
        var (t, e) = (turn * Math.PI / 180, elevation * Math.PI / 180);
        var corners = new List<(double X, double Y)>();
        foreach (var u in new[] { -0.5, 0.5 })
        {
            foreach (var v in new[] { -0.5, 0.5 })
            {
                foreach (var w in new[] { -0.5, 0.5 })
                {
                    var away = (v * Math.Cos(t)) - (u * Math.Sin(t));
                    corners.Add(((u * Math.Cos(t)) + (v * Math.Sin(t)), -((0.5 * w * Math.Cos(e)) + (away * Math.Sin(e)))));
                }
            }
        }

        // Each grid line and edge of the box ends on the outline, so the box is as large as these lines.
        var drawn = ReadGrid(layout);
        var scale = (drawn.Right - drawn.X) / (corners.Max(corner => corner.X) - corners.Min(corner => corner.X));
        var (left, top) = (corners.Min(corner => corner.X), corners.Min(corner => corner.Y));
        return [.. corners.Select(corner => new PointD(drawn.X + ((corner.X - left) * scale), drawn.Y + ((corner.Y - top) * scale)))];
    }

    /// <summary>Reads the extent of the first lines in the picture, which are those on the floor and the far walls of the box.</summary>
    private static RectD ReadGrid(PlotLayout layout)
    {
        var lines = XDocument.Parse(SvgFile.Write(layout.Picture)).Descendants()
            .First(element => element.Name.LocalName == "path" && element.Attribute("stroke") is not null);
        var points = lines.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries).SelectMany(SvgFile.ReadPart).ToArray();
        var (left, top) = (points.Min(point => point.X), points.Min(point => point.Y));
        return new(left, top, points.Max(point => point.X) - left, points.Max(point => point.Y) - top);
    }

    /// <summary>Finds how far a rectangle is from a box, measured straight out from the edge of the box that it is beyond.</summary>
    private static double FindDistance(RectD label, PointD[] corners)
    {
        PointD[] rectangle = [new(label.X, label.Y), new(label.Right, label.Y), new(label.X, label.Bottom), new(label.Right, label.Bottom)];
        var farthest = double.NegativeInfinity;
        foreach (var from in corners)
        {
            foreach (var to in corners)
            {
                var along = to - from;
                if (along.Length > 1)
                {
                    var (x, y) = (-along.Y / along.Length, along.X / along.Length);
                    farthest = Math.Max(
                        farthest, rectangle.Min(point => (point.X * x) + (point.Y * y)) - corners.Max(point => (point.X * x) + (point.Y * y)));
                }
            }
        }

        return farthest;
    }
}
