// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Plot.Tests;

public class EqualUnitsTests
{
    // The issue asks for this difference in units of the page.
    private const double Tolerance = 1e-9;

    // Ends a layout that never returns. The tests take seconds, but a busy build machine can be tens of times slower.
    private const int TimeLimit = 300_000;

    private static readonly FixedTextMeasurer _text = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<double, double, double, double, bool, bool> Limits => new()
    {
        { 0, 1, 0, 1, false, false },
        { 0, 10, 0, 2, false, false },
        { 0, 2, 0, 10, false, false },
        { -7.5, -2.25, -40, -35, false, false },
        { -3, 5, -1, 4, true, false },
        { -3, 5, -1, 4, false, true },
        { -3, 5, -1, 4, true, true },
        { 1e6, 1e6 + 3, 0.001, 2.5, false, false },
    };

    [Theory]
    [MemberData(nameof(Limits))]
    public void OneUnitHasTheSameLengthOnBothAxes(double left, double right, double low, double high, bool reverseX, bool reverseY)
    {
        var x = Axis.Linear(new Range<double>(left, right));
        var y = Axis.Linear(new Range<double>(low, high));
        var panel = Plots.Points([left, right], [low, high]).WithX(reverseX ? x.Reverse() : x).WithY(reverseY ? y.Reverse() : y);
        foreach (var page in new SizeD[] { new(640, 480), new(480, 640) })
        {
            var layout = Figure.Single(panel.WithEqualUnits()).Prepare(Token)
                .Layout(page, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture, Token);
            var placed = Assert.Single(layout.Panels);
            CheckUnits(placed);
            Assert.Equal((right - left) / (high - low), placed.PlotArea.Width / placed.PlotArea.Height, Tolerance);

            // The limits stay at the ends of the plot area.
            Assert.Equal(reverseX ? placed.PlotArea.Right : placed.PlotArea.X, placed.X!.ToPosition(left), Tolerance);
            Assert.Equal(reverseY ? placed.PlotArea.Y : placed.PlotArea.Bottom, placed.Y!.ToPosition(low), Tolerance);
        }
    }

    [Theory]
    [InlineData(10, 2)]
    [InlineData(2, 10)]
    public void ThePlotAreaShrinksInOneDirectionAroundTheMiddleOfItsSpace(int width, int height)
    {
        // Chosen ticks have labels of one width, so the space does not depend on the setting.
        var panel = Plots.Line([0, width], [0, height])
            .WithX(Axis.Linear(new Range<int>(0, width)).WithTicks([0, 1, 2]))
            .WithY(Axis.Linear(new Range<int>(0, height)).WithTicks([0, 1, 2]));
        var page = new SizeD(640, 480);
        var full = Layout(Figure.Single(panel), page).Panels[0].PlotArea;
        var area = Layout(Figure.Single(panel.WithEqualUnits()), page).Panels[0].PlotArea;

        Assert.Equal((double)width / height, area.Width / area.Height, Tolerance);
        Assert.Equal(full.X + (full.Width / 2), area.X + (area.Width / 2), Tolerance);
        Assert.Equal(full.Y + (full.Height / 2), area.Y + (area.Height / 2), Tolerance);
        Assert.Equal(width > height ? full.Width : full.Height, width > height ? area.Width : area.Height, Tolerance);
        Assert.True(width > height ? area.Height < full.Height / 2 : area.Width < full.Width / 2);
    }

    [Fact]
    public void AutomaticLimitsStayTheSameAndTheSummarySaysTheSetting()
    {
        var panel = Plots.Points([0, 10], [0, 2]);
        var plain = Figure.Single(panel).Prepare(Token);
        var equal = Figure.Single(panel.WithEqualUnits()).Prepare(Token);

        Assert.Equal("X from -0.5 to 10.5. Y from -0.1 to 2.1. layer-1 (Points), 2 rows.", ToDecimals(plain.Summary));
        Assert.Equal(
            "X from -0.5 to 10.5. Y from -0.1 to 2.1. One unit has the same length on both axes. layer-1 (Points), 2 rows.",
            ToDecimals(equal.Summary));
        Assert.Equal(plain.Panels[0].X.Domain, equal.Panels[0].X.Domain);
        Assert.Equal(plain.Panels[0].Y.Domain, equal.Panels[0].Y.Domain);

        // Limits from integers are exact fractions in a summary.
        static string ToDecimals(string summary) => summary.Replace("-1/2 ", "-0.5 ", StringComparison.Ordinal)
            .Replace("21/2", "10.5", StringComparison.Ordinal).Replace("-1/10", "-0.1", StringComparison.Ordinal)
            .Replace("21/10", "2.1", StringComparison.Ordinal);
    }

    [Fact]
    public void ALargerPageIsNeverRefusedAndNoLabelsOverlap()
    {
        var random = new Philox(1233);
        for (var i = 0; i < 12; i++)
        {
            double[] sizes = [1, 2, 3, 7.5, 10, 25, 99, 0.3];
            var (width, height) = (Pick(sizes), Pick(sizes));
            var (left, low) = (Pick([0, -1.5, 100]), Pick([0, -20, 1e4]));
            var x = Axis.Linear(new Range<double>(left, left + width));
            var y = Axis.Linear(new Range<double>(low, low + height));
            x = Pick([x, x.WithTitle("Distance along the river from the first bridge"), x.WithTitle("x").Reverse()]);
            y = Pick([y, y.WithTitle("Distance across the river from the west bank"), y.WithTitle("y").Reverse()]);
            if (random.NextDouble() < 0.25)
            {
                x = x.WithTicks([left + (width / 20), left + width], ["the start of the river", "z"]);
            }

            var figure = Figure.Single(Plots.Line([left, left + width], [low, low + height]).WithX(x).WithY(y).WithEqualUnits()).Prepare(Token);
            var before = new bool[16];
            for (var w = 40; w <= 640; w += 40)
            {
                var fits = false;
                for (var j = 0; j < before.Length; j++)
                {
                    var page = new SizeD(w, 40 + (40 * j));
                    var layout = FigureLayout.Create(figure, page, _text, out var faults, Token);
                    Assert.False(
                        layout is null && (fits || before[j]),
                        $"Case {i}, {figure.Summary} A page of {page} is refused, but a smaller one is not. {string.Join(' ', faults.Select(f => f.Message))}");
                    before[j] = fits = layout is not null;
                    if (layout is not null)
                    {
                        CheckUnits(layout.Panels[0]);
                        CheckLabels(layout, page, $"Case {i}, {figure.Summary}");
                    }
                }
            }
        }

        T Pick<T>(T[] values) => values[(int)(random.NextDouble() * values.Length)];
    }

    [Fact]
    public void ATiedPanelWithoutEqualUnitsDoesNotRefuseALargerPage()
    {
        // The vertical labels of the second panel set the left margin of both.
        var figure = Figure.Grid(1, 2, Route(0.6).WithEqualUnits(), Route(1.2)).WithSharedX(AxisSharing.Row).Prepare(Token);
        var drawn = Enumerable.Range(10, 60).Select(step => FigureLayout.Create(figure, new(328, 10 * step), _text, out _, Token) is not null).ToArray();
        Assert.Contains(true, drawn);
        Assert.DoesNotContain(false, drawn.SkipWhile(fits => !fits));

        static Panel Route(double north) => Plots.Line([0.0, 3], [0.0, north])
            .WithX(Axis.Linear().WithTitle("East (km)")).WithY(Axis.Linear().WithTitle("North (km)"));
    }

    [Fact(Timeout = TimeLimit)]
    public Task SharedGridsEndAndStayAligned() => Task.Run(() =>
    {
        var random = new Philox(2173);
        var drawn = 0;
        for (var i = 0; i < 40; i++)
        {
            var (rows, columns) = Pick([(1, 2), (2, 1), (2, 2), (1, 3)]);
            var (x, y) = (Pick(Enum.GetValues<AxisSharing>()), Pick(Enum.GetValues<AxisSharing>()));
            double[] sizes = [1, 2, 4, 7.5, 12, 20];
            var panels = Enumerable.Range(0, rows * columns).Select(cell => Plots.Line([0, Pick(sizes)], [0, Pick(sizes)])
                .WithX(Axis.Linear().WithTitle(Pick(["", "x"]))).WithY(Axis.Linear().WithTitle(Pick(["", "y"])))
                .WithEqualUnits(cell == 0 || random.NextDouble() < 0.7)).ToArray();
            var figure = Figure.Grid(rows, columns, panels).WithSharedX(x).WithSharedY(y).Prepare();
            var before = new bool[7];
            for (var width = 1; width <= 7; width++)
            {
                var fits = false;
                for (var height = 0; height < before.Length; height++)
                {
                    var page = new SizeD(columns * 45 * width, rows * 45 * (height + 1));
                    var layout = FigureLayout.Create(figure, page, _text, out _, TestContext.Current.CancellationToken);
                    var name = $"Case {i}, x by {x}, y by {y}, {page}, {figure.Summary}";
                    Assert.False(layout is null && (fits || before[height]), $"{name} is refused, but a smaller page is not.");
                    before[height] = fits = layout is not null;
                    if (layout is not null)
                    {
                        drawn++;
                        Check(layout, panels, (x, y), columns, name);
                        CheckLabels(layout, page, name);
                    }
                }
            }
        }

        Assert.True(drawn > 500);

        T Pick<T>(T[] values) => values[(int)(random.NextDouble() * values.Length)];

        static void Check(PlotLayout layout, Panel[] panels, (AxisSharing X, AxisSharing Y) sharing, int columns, string name)
        {
            for (var i = 0; i < panels.Length; i++)
            {
                var (panel, area) = (layout.Panels[i], Local(layout.Panels[i]));
                Assert.True(area.X >= 0 && area.Y >= 0 && area.Right <= panel.Bounds.Width && area.Bottom <= panel.Bounds.Height, name);
                if (panels[i].EqualUnits)
                {
                    CheckUnits(panel);
                }

                for (var j = 0; j < i; j++)
                {
                    var other = Local(layout.Panels[j]);
                    Assert.True(
                        Group(sharing.X, i) != Group(sharing.X, j) || (Near(area.X, other.X) && Near(area.Width, other.Width)), name);
                    Assert.True(
                        Group(sharing.Y, i) != Group(sharing.Y, j) || (Near(area.Y, other.Y) && Near(area.Height, other.Height)), name);
                }
            }

            int Group(AxisSharing scope, int cell) => scope switch
            {
                AxisSharing.Grid => 0,
                AxisSharing.Row => cell / columns,
                AxisSharing.Column => cell % columns,
                _ => cell,
            };

            static bool Near(double a, double b) => Math.Abs(a - b) < Tolerance;

            static RectD Local(PanelLayout panel) =>
                new(panel.PlotArea.X - panel.Bounds.X, panel.PlotArea.Y - panel.Bounds.Y, panel.PlotArea.Width, panel.PlotArea.Height);
        }
    }, TestContext.Current.CancellationToken);

    [Fact]
    public void OtherTicksAreTriedBeforeAPageIsRefused()
    {
        // From a height of about 265, the first choice of ticks for y leaves too little width for the long label of x.
        var x = Axis.Linear(new Range<int>(0, 3)).WithTicks([0.15, 3], ["the start of the river", "z"]);
        var y = Axis.Linear(new Range<int>(-20, -17)).WithTitle("Distance across the river from the west bank");
        var figure = Figure.Single(Plots.Line([0, 3], [-20, -17]).WithX(x).WithY(y).WithEqualUnits()).Prepare(Token);
        var text = new FixedTextMeasurer(12, 40, 10);
        var drawn = Enumerable.Range(200, 200).Select(height => FigureLayout.Create(figure, new(480, height), text, out _, Token) is not null).ToArray();

        Assert.Contains(true, drawn);
        Assert.DoesNotContain(false, drawn.SkipWhile(fits => !fits));
    }

    [Theory]
    [InlineData("category")]
    [InlineData("base-10 logarithmic")]
    [InlineData("square-root")]
    [InlineData("UTC time")]
    public void AnotherKindOfAxisIsReportedBeforeLayout(string kind)
    {
        DateTimeOffset[] dates = [new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2024, 2, 1, 0, 0, 0, TimeSpan.Zero)];
        int[] numbers = [1, 2];
        var (across, up) = kind switch
        {
            "category" => (Plots.Points(["A", "B"], numbers).WithX(Axis.Category()), Plots.Points(numbers, ["A", "B"]).WithY(Axis.Category())),
            "UTC time" => (Plots.Points(dates, numbers).WithX(Axis.Utc()), Plots.Points(numbers, dates).WithY(Axis.Utc())),
            _ => (Plots.Points(numbers, numbers).WithX(Nonlinear()), Plots.Points(numbers, numbers).WithY(Nonlinear())),
        };

        Check(across, "x");
        Check(up, "y");

        // Without the setting, the same panels have nothing to report.
        Figure.Grid(1, 2, across, up).Prepare(Token);

        void Check(Panel panel, string channel)
        {
            Assert.False(Figure.Single(panel.WithEqualUnits()).TryPrepare(out _, out var diagnostics));
            var fault = Assert.Single(diagnostics);
            Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "panel-1", null, channel), (fault.Code, fault.Panel, fault.Layer, fault.Channel));
            Assert.Equal($"The {channel} axis of panel 'panel-1' is a {kind} axis. Equal units need two linear axes.", fault.Message);
        }

        Axis Nonlinear() => kind == "square-root" ? Axis.SquareRoot() : Axis.Log10();
    }

    [Fact]
    public void BothWrongAxesAreReported()
    {
        var panel = Plots.Bars(["A", "B"], [1, 2]).WithY(Axis.SquareRoot()).WithEqualUnits();
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
        Assert.Equal(["x", "y"], diagnostics.Select(fault => fault.Channel));
    }

    [Fact]
    public void APanelWithoutTheSettingKeepsItsSvg()
    {
        var panel = Plots.Points([0, 10], [0, 2]).WithX(Axis.Linear().WithTitle("x")).WithY(Axis.Linear().WithTitle("y"));
        var equal = panel.WithEqualUnits();

        Assert.NotEqual(panel, equal);
        Assert.Equal(panel, equal.WithEqualUnits(false));
        Assert.Equal(Write(panel), Write(equal.WithEqualUnits(false)));
        Assert.NotEqual(Write(panel), Write(equal));

        static byte[] Write(Panel panel)
        {
            using var stream = new MemoryStream();
            Figure.Single(panel).Layout(Token).WriteSvg(stream);
            return stream.ToArray();
        }
    }

    [Fact]
    public void EveryChangeToAPanelKeepsTheSetting()
    {
        var axis = Axis.Linear().WithTitle("Distance");
        var layer = Mark.RuleY(1).WithKey("rule");
        var first = Plots.Points([0, 10], [0, 2]);
        var points = first.Layers[0];

        Assert.Equal(first.Add(layer).WithEqualUnits(), first.WithEqualUnits().Add(layer));
        Assert.Equal(first.WithX(axis).WithY(axis).WithEqualUnits(), first.WithEqualUnits().WithX(axis).WithY(axis));
        Assert.Equal(first.WithBarLayout(BarLayout.Stacked).WithEqualUnits(), first.WithEqualUnits().WithBarLayout(BarLayout.Stacked));
        Assert.Equal(first.WithEqualUnits(), first.WithEqualUnits().ReplaceLayer(points.Key!, points));
        Assert.Equal(first.WithEqualUnits().GetHashCode(), first.WithEqualUnits().WithEqualUnits().GetHashCode());
    }

    [Fact]
    public void EachPanelOfAGridStaysInItsCell()
    {
        var figure = Figure.Grid(2, 2, Box(10, 2), Box(2, 10), Box(1, 1), Box(3, 4)).WithTitle("Four shapes");
        var layout = Layout(figure, new(640, 480));

        Assert.Equal([5, 0.2, 1, 0.75], layout.Panels.Select(panel => Math.Round(panel.PlotArea.Width / panel.PlotArea.Height, 9)));
        foreach (var panel in layout.Panels)
        {
            CheckUnits(panel);
            var (cell, area) = (panel.Bounds, panel.PlotArea);
            Assert.True(area.X >= cell.X && area.Y >= cell.Y && area.Right <= cell.Right && area.Bottom <= cell.Bottom, $"{area} leaves {cell}.");
        }

        CheckLabels(layout, new(640, 480), "Four shapes");
    }

    [Fact]
    public void ASharedAxisGetsOneLengthThatSuitsEveryPanel()
    {
        // The tall panel leaves the least room for a unit, and the wide one must follow it along the shared axis.
        var page = new SizeD(640, 480);
        var wide = Box(10, 2);
        var tall = Box(10, 40);
        var layout = Layout(Figure.Grid(1, 2, wide, tall).WithSharedX(), page);
        var (first, second) = (layout.Panels[0], layout.Panels[1]);

        CheckUnits(first);
        CheckUnits(second);
        Assert.Equal(first.PlotArea.Width, second.PlotArea.Width, Tolerance);
        Assert.Equal(first.PlotArea.X - first.Bounds.X, second.PlotArea.X - second.Bounds.X, Tolerance);
        Assert.Equal(20 * first.PlotArea.Height, second.PlotArea.Height, 1e-6);

        // A panel without the setting takes the width of the shared axis and keeps all of its height.
        var plain = Layout(Figure.Grid(1, 2, tall, wide.WithEqualUnits(false)).WithSharedX(), page);
        CheckUnits(plain.Panels[0]);
        Assert.Equal(plain.Panels[0].PlotArea.Width, plain.Panels[1].PlotArea.Width, Tolerance);
        Assert.Equal(Layout(Figure.Grid(1, 2, wide.WithEqualUnits(false), tall.WithEqualUnits(false)).WithSharedX(), page).Panels[0].PlotArea.Height,
            plain.Panels[1].PlotArea.Height, Tolerance);
    }

    [Fact]
    public void PanelsTiedThroughAnotherPanelShareTheLengthOfAUnit()
    {
        // Panels 1 and 3 share x, and panels 3 and 4 share y. Panel 2 shares an axis with panels 1 and 4 but does not have the setting.
        var figure = Figure.Grid(2, 2, Box(10, 2), Box(4, 2, false), Box(10, 5), Box(4, 5))
            .WithSharedX(AxisSharing.Column).WithSharedY(AxisSharing.Row);
        var layout = Layout(figure, new(640, 480));
        var lengths = layout.Panels.SelectMany(panel =>
            new[] { LengthOfUnit(panel.X!, panel.PlotArea.Width), LengthOfUnit(panel.Y!, panel.PlotArea.Height) }).ToArray();
        Assert.All(lengths, length => Assert.Equal(lengths[0], length, Tolerance));

        // With only panels 1 and 4 tied, each has a length of its own.
        var apart = Layout(Figure.Grid(2, 2, Box(10, 2), Box(4, 2, false), Box(10, 5, false), Box(4, 5))
            .WithSharedX(AxisSharing.Column).WithSharedY(AxisSharing.Row), new(640, 480));
        CheckUnits(apart.Panels[0]);
        CheckUnits(apart.Panels[3]);
        Assert.NotEqual(
            LengthOfUnit(apart.Panels[0].X!, apart.Panels[0].PlotArea.Width), LengthOfUnit(apart.Panels[3].X!, apart.Panels[3].PlotArea.Width), 1.0);
    }

    [Fact]
    public void AnAxisThatBecomesTooShortIsReportedWithTheCause()
    {
        Assert.Null(FigureLayout.Create(Figure.Single(Box(1000, 1)).Prepare(Token), new(640, 480), _text, out var faults, Token));
        var fault = Assert.Single(faults);
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "y"), (fault.Code, fault.Channel));
        Assert.EndsWith("Equal units shorten this axis to match the other one.", fault.Message, StringComparison.Ordinal);

        // A page that is too small for the labels in any case does not blame the setting.
        Assert.Null(FigureLayout.Create(Figure.Single(Box(10, 10)).Prepare(Token), new(40, 300), _text, out faults, Token));
        Assert.DoesNotContain("Equal units", Assert.Single(faults).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(1e-310)]
    public void LimitsWithAnExtremeWidthKeepEqualUnits(double limit)
    {
        var axis = Axis.Linear(new Range<double>(-limit, limit)).WithTicks(System.Array.Empty<double>());
        var layout = Layout(Figure.Single(Plots.Line([-limit, limit], [-limit, limit]).WithX(axis).WithY(axis).WithEqualUnits()), new(640, 480));
        var area = layout.Panels[0].PlotArea;
        Assert.Equal(area.Height, area.Width, Tolerance);
        Assert.Equal(480 - 16, area.Height, Tolerance);
    }

    [Fact]
    public void APanelWithoutLimitsIgnoresTheSetting()
    {
        var panel = Plots.Points([double.NaN], [1.0]);
        var page = new SizeD(640, 480);
        Assert.Equal(Layout(Figure.Single(panel), page).Panels[0].PlotArea, Layout(Figure.Single(panel.WithEqualUnits()), page).Panels[0].PlotArea);
    }

    [Fact]
    public void TheTitlesStayAsFarFromTheirAxesAsWithoutTheSetting()
    {
        foreach (var (width, height) in new[] { (10, 2), (2, 10) })
        {
            var ticks = new[] { 0, 1, 2 };
            var panel = Plots.Line([0, width], [0, height])
                .WithX(Axis.Linear(new Range<int>(0, width)).WithTicks(ticks).WithTitle("Across"))
                .WithY(Axis.Linear(new Range<int>(0, height)).WithTicks(ticks).WithTitle("Up"));
            Assert.Equal(Distances(panel), Distances(panel.WithEqualUnits()));
        }

        static (double Below, double Left) Distances(Panel panel)
        {
            var layout = Layout(Figure.Single(panel), new(640, 480));
            var area = layout.Panels[0].PlotArea;
            var across = Assert.Single(layout.Labels, label => label.Role == LabelRole.XTitle).Box;
            var up = Assert.Single(layout.Labels, label => label.Role == LabelRole.YTitle).Box;
            return (Math.Round(across.Y - area.Bottom, 6), Math.Round(area.X - up.Right, 6));
        }
    }

    [Fact]
    public void AShorterAxisGetsFewerTicks()
    {
        Assert.Equal(11, Count(Box(10, 2, false)));
        Assert.Equal(5, Count(Box(10, 2)));

        static int Count(Panel panel) => Layout(Figure.Single(panel), new(640, 480)).Labels.Count(label => label.Role == LabelRole.YTick);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ALongLabelAtOneEndStaysOnThePage(int tick)
    {
        // The label is 540 units long. In the middle of its space, the axis would push one end of it off the page.
        var x = Axis.Linear(new Range<int>(0, 2)).WithTicks([tick], [new string('n', 90)]);
        var figure = Figure.Single(Plots.Line([0, 2], [0, 10]).WithX(x).WithY(Axis.Linear().WithMargin(0)).WithEqualUnits());
        var layout = Layout(figure, new(640, 480));

        CheckUnits(layout.Panels[0]);
        CheckLabels(layout, new(640, 480), "One long label");
    }

    [Fact]
    public void AVerticalTitleStopsBeforeALongTickLabel()
    {
        // The title reaches down to the row of the tick labels. The first of those starts far to the left of the axis.
        var x = Axis.Linear(new Range<int>(0, 3)).WithTicks([0.15], ["the start of the river"]);
        var y = Axis.Linear().WithMargin(0).WithTitle(new string('n', 60));
        var page = new SizeD(640, 380);
        CheckLabels(Layout(Figure.Single(Plots.Line([0, 3], [0, 10]).WithX(x).WithY(y).WithEqualUnits()), page), page, "A long title");
    }

    [Fact]
    public void AHorizontalTitleStopsBeforeALowTickLabel()
    {
        // The label is beside the lower end of the axis, and most of it is below the end only after the axis becomes shorter.
        var x = Axis.Linear(new Range<int>(0, 10)).WithTicks(System.Array.Empty<double>()).WithTitle(new string('n', 50));
        var y = Axis.Linear(new Range<int>(0, 2)).WithTicks([0.12], ["bottom"]);
        var page = new SizeD(640, 480);
        var figure = Figure.Single(Plots.Line([0, 10], [0, 2]).WithX(x).WithY(y).WithEqualUnits());
        var layout = FigureLayout.Create(figure.Prepare(Token), page, new FixedTextMeasurer(12, 40, 10), out var faults, Token);
        Assert.Empty(faults);
        CheckLabels(layout!, page, "A low label");
    }

    [Fact]
    public async Task ColumnsThatPullInOppositeDirectionsAreSettled()
    {
        // One column gets wider when the other gets narrower. Taking the last widths each time would alternate without end.
        var x = Axis.Linear(new Range<int>(0, 12)).WithTicks(System.Array.Empty<double>());
        var y = Axis.Linear(new Range<int>(0, 12));
        var first = Plots.Line([0, 12], [0, 12]).WithX(x).WithY(y).WithEqualUnits();
        var second = first.WithX(x.WithTitle("x"));
        var third = first.WithY(y.WithTicks([0.0, 0.6], ["a", "b"]));
        var figure = Figure.Grid(2, 2, first, second, third, third).WithSharedX(AxisSharing.Column);

        var layout = await Task.Run(() => Layout(figure, new(496, 544)), Token).WaitAsync(TimeSpan.FromMilliseconds(TimeLimit), Token);
        Assert.All(layout.Panels, CheckUnits);
        Assert.Equal(layout.Panels[0].PlotArea.Width, layout.Panels[2].PlotArea.Width, Tolerance);
        Assert.Equal(layout.Panels[1].PlotArea.Width, layout.Panels[3].PlotArea.Width, Tolerance);
        Assert.All(layout.Panels, panel => Assert.True(panel.PlotArea.Width >= 200));
    }

    [Fact]
    public void AnInheritedAxisIsCheckedAfterSharing()
    {
        // The first panel sets no horizontal axis, so it takes the kind of the second.
        var rule = Panel.Create(Mark.RuleY(1)).WithY(Axis.Linear(new Range<int>(0, 12)));
        foreach (var (line, kind) in new[]
        {
            (Plots.Line([1, 10], [0, 12]).WithX(Axis.Log10()), "base-10 logarithmic"),
            (Plots.Bars(["A", "B"], [1, 2]), "category"),
        })
        {
            var figure = Figure.Grid(1, 2, rule.WithEqualUnits(), line).WithSharedX();
            Assert.False(figure.TryPrepare(out _, out var diagnostics));
            var fault = Assert.Single(diagnostics);
            Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "panel-1", "x"), (fault.Code, fault.Panel, fault.Channel));
            Assert.Contains($"is a {kind} axis", fault.Message, StringComparison.Ordinal);
            Assert.True(Figure.Grid(1, 2, rule, line).WithSharedX().TryPrepare(out _, out _));
        }
    }

    [Fact]
    public void AxesThatAreNotSharedChooseTheirOwnTicks()
    {
        // Only a step of 1 fits the vertical axis of the second panel. The first needs a step of 2, whose labels are short.
        var figure = Figure.Grid(3, 1, Tall(4), Tall(1), Tall(10)).WithSharedX();
        var layout = Layout(figure, new(242, 826));
        Assert.All(layout.Panels, CheckUnits);

        static Panel Tall(int height) => Plots.Line([0, 20], [0, height])
            .WithX(Axis.Linear().WithMargin(0).WithTicks(System.Array.Empty<double>()))
            .WithY(Axis.Linear().WithMargin(0)).WithEqualUnits();
    }

    [Fact]
    public void ThePageIsDrawnIfSomeTicksFit()
    {
        // A search of every pair of automatic steps found ticks that fit these pages. The usual choice of ticks does not.
        var text = new FixedTextMeasurer(9, 9, 3);
        var single = Figure.Single(At(1, 4, 0, "", ""));
        CheckUnits(Assert.Single(FigureLayout.Create(single.Prepare(Token), new(247, 171), text, out _, Token)!.Panels));

        // The panels share the vertical axis, so they must also agree on its ticks.
        var shared = Figure.Grid(1, 3, At(4, 4, -20, "", "y"), At(12, 4, -20, "x", ""), At(2, 1, -20, "x", "")).WithSharedY();
        var layout = FigureLayout.Create(shared.Prepare(Token), new(853, 120), text, out _, Token);
        Assert.NotNull(layout);
        Assert.All(layout.Panels, panel =>
        {
            CheckUnits(panel);
            Assert.Equal(layout.Panels[0].PlotArea.Height, panel.PlotArea.Height, Tolerance);
        });

        // The horizontal axis needs other ticks too. These panels share only the vertical one.
        var tall = Figure.Grid(3, 1, At(2, 4, 1000, "x", ""), At(1, 1, 1000, "", ""), At(4, 1, 1000, "x", "")).WithSharedY();
        layout = FigureLayout.Create(tall.Prepare(Token), new(320, 2251), new FixedTextMeasurer(12, 40, 10), out _, Token);
        Assert.NotNull(layout);
        Assert.All(layout.Panels, CheckUnits);

        static Panel At(int width, int height, int low, string x, string y) => Plots.Line([100, 100 + width], [low, low + height])
            .WithX(Axis.Linear().WithMargin(0).WithTitle(x)).WithY(Axis.Linear().WithMargin(0).WithTitle(y)).WithEqualUnits();
    }

    private static Panel Box(int width, int height, bool equal = true)
    {
        return Plots.Line([0, width], [0, height])
            .WithX(Axis.Linear().WithMargin(0).WithTitle("x")).WithY(Axis.Linear().WithMargin(0).WithTitle("y")).WithEqualUnits(equal);
    }

    private static PlotLayout Layout(Figure figure, SizeD page)
    {
        var layout = FigureLayout.Create(figure.Prepare(), page, _text, out var faults, Token);
        Assert.Empty(faults.Select(fault => fault.Message));
        return layout!;
    }

    private static void CheckUnits(PanelLayout panel)
    {
        var (x, y) = (LengthOfUnit(panel.X!, panel.PlotArea.Width), LengthOfUnit(panel.Y!, panel.PlotArea.Height));
        Assert.Equal(x, y, Tolerance);
    }

    // Measure from the ends. The difference between two positions far outside the limits would lose digits.
    private static double LengthOfUnit(PlotScale scale, double length) => length / (scale.Domain.End - scale.Domain.Start).ToDouble();

    /// <summary>Checks that every label is on the page and that no two of them overlap each other or a plot area.</summary>
    private static void CheckLabels(PlotLayout layout, SizeD page, string figure)
    {
        var boxes = layout.Labels.Select(label => label.Box).Concat(layout.Panels.Select(panel => panel.PlotArea)).ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            Assert.True(
                box.X >= -0.001 && box.Y >= -0.001 && box.Right <= page.Width + 0.001 && box.Bottom <= page.Height + 0.001,
                $"{figure} {box} leaves a page of {page}.");
            foreach (var other in boxes.AsSpan(0, i))
            {
                var width = Math.Min(box.Right, other.Right) - Math.Max(box.X, other.X);
                var height = Math.Min(box.Bottom, other.Bottom) - Math.Max(box.Y, other.Y);
                Assert.False(width > 0.001 && height > 0.001, $"{figure} {box} and {other} overlap on a page of {page}.");
            }
        }
    }
}
