// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks how contours are drawn and described. <see cref="ContourTests"/> checks where the lines go.</summary>
public class ContourLayerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly double[] _three = [0, 1, 2];

    [Fact]
    public void OneLayerDrawsEachLevelOfTheErrorsAndDescribesThem()
    {
        var layer = Mark.Contours(FitError, new(-2, 3), new(-2, 2), 101, 81, [1, 1.5, 2, 2.5]).WithKey("error").WithTitle("Error");
        var panel = Panel.Create(layer).WithX(Axis.Linear().WithTitle("Slope")).WithY(Axis.Linear().WithTitle("Intercept"));
        var prepared = Figure.Single(panel).Prepare(Token);

        // This checks that the layout has nothing to report, such as series that look alike.
        var layout = FixedTextLayout.Create(prepared);
        // The last line is the sample in the legend.
        var lines = SvgFile.Read(layout.Picture).Lines[..^1];
        var table = prepared.GetTable("error");
        var levels = table.Values<double>("level");
        var numbers = table.Values<int>("line");
        Assert.Equal([1, 1.5, 2, 2.5], levels.Distinct());
        Assert.Equal(7, numbers.Distinct().Count());

        // The error is √(1/2 + 2/3 · (slope - 1/2)² + intercept²). Three levels fit inside the grid. The last one would reach an
        // intercept of 2.4, so the grid cuts it into four lines. A label leaves a closed line in one piece and cuts an open one in two.
        Assert.Equal(3 + (2 * 4), lines.Length);
        Assert.Equal(["1", "1.5", "2", "2.5", "2.5", "2.5", "2.5"], layout.Labels.Where(label => label.Role == LabelRole.Level).Select(label => label.Text));
        Assert.Equal(
            "Slope from -2.25 to 3.25. Intercept from -2.2 to 2.2. Error (lines of equal value), levels 1, 1.5, 2, 2.5, "
                + "8181 grid positions, 0 missing. Lowest value 0.7071 at Slope 0.5 and Intercept 0. "
                + "Highest value 2.944 at Slope -2 and Intercept -2.",
            prepared.Summary);
        Assert.Single(layout.Labels, label => label.Role == LabelRole.Legend);
    }

    [Fact]
    public void AxesMoveTheLinesAndLeaveTheTableAlone()
    {
        // The level passes through (1, 100), (10, 10) and (100, 1).
        var layer = Mark.Contours([1, 10, 100], [1, 10, 100], Tensor([0, 1, 2, 1, 2, 3, 2, 3, 4]), [2]).WithKey("sum");
        var panel = Panel.Create(layer);
        var plain = Figure.Single(panel).Prepare(Token);
        var log = Figure.Single(panel.WithX(Axis.Log10()).WithY(Axis.Log10().Reverse())).Prepare(Token);

        foreach (var name in (string[])["x", "y", "level"])
        {
            Assert.Equal(plain.GetTable("sum").ExactValues(name), log.GetTable("sum").ExactValues(name));
        }

        Assert.NotEqual(SvgFile.Write(FixedTextLayout.Create(plain).Picture), SvgFile.Write(FixedTextLayout.Create(log).Picture));
        foreach (var prepared in (PreparedFigure[])[plain, log])
        {
            var layout = FixedTextLayout.Create(prepared);
            var line = ReadLabeledLine(layout);
            var (x, y) = (layout.Panels[0].X!, layout.Panels[0].Y!);
            FixedTextLayout.CheckPoint(new(x.ToPosition(1), y.ToPosition(100)), line[0]);
            FixedTextLayout.CheckPoint(new(x.ToPosition(100), y.ToPosition(1)), line[^1]);

            // The label hides the middle point on the second figure only.
            var middle = new PointD(x.ToPosition(10), y.ToPosition(10));
            Assert.Contains([.. line.Select(Distance), Distance(Center(Assert.Single(Levels(layout))))], distance => distance < 0.001);

            double Distance(PointD point) => double.Hypot(point.X - middle.X, point.Y - middle.Y);
        }
    }

    [Theory]
    [InlineData(3.9)]
    [InlineData(99)]
    public void TheGridSetsTheLimitsWhateverTheLinesDo(double level)
    {
        // The first level cuts off one corner. The second has no line.
        var panel = Panel.Create(Mark.Contours(_three, [0, 10, 20], Tensor([double.NaN, 1, 2, 1, 2, 3, 2, 3, 4]), [level]));
        var prepared = Figure.Single(panel.WithX(Axis.Linear().WithMargin(0)).WithY(Axis.Linear().WithMargin(0))).Prepare(Token);
        Assert.StartsWith("X from 0 to 2. Y from 0 to 20.", prepared.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ALineStopsAtFixedLimits()
    {
        // x + y = 2 enters the square from 0.5 to 1.25 at (1.25, 0.75) and leaves it at (0.75, 1.25).
        var axis = Axis.Linear(new Range<double>(0.5, 1.25));
        var layer = Mark.Contours(_three, _three, Tensor([0, 1, 2, 1, 2, 3, 2, 3, 4]), [2]);
        var layout = FixedTextLayout.Create(Figure.Single(Panel.Create(layer).WithX(axis).WithY(axis)).Prepare(Token));
        var line = ReadLabeledLine(layout);
        var (x, y) = (layout.Panels[0].X!, layout.Panels[0].Y!);
        FixedTextLayout.CheckPoint(new(x.ToPosition(0.75), y.ToPosition(1.25)), line[0]);
        FixedTextLayout.CheckPoint(new(x.ToPosition(1.25), y.ToPosition(0.75)), line[^1]);
    }

    [Fact]
    public void AGridPositionWithoutALogarithmIsAFault()
    {
        var panel = Panel.Create(Mark.Contours(_three, [1, 2, 3], Tensor([0, 1, 2, 1, 2, 3, 2, 3, 4]), [2])).WithX(Axis.Log10());
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal((PlotDiagnosticCode.InvalidData, "layer-1", "x", null), (diagnostic.Code, diagnostic.Layer, diagnostic.Channel, diagnostic.Row));
    }

    [Fact]
    public void LevelsWithoutALineAreListedAndAGridWithoutLinesStillHasValues()
    {
        var prepared = Prepare([0, 1, 2, 1, 2, 3, 2, 3, 4], [-1, 9]);
        Assert.Equal([-1.0, 9], prepared.GetTable("layer-1").EmptyLevels);
        Assert.Equal(
            "X from -0.1 to 2.1. Y from -0.1 to 2.1. layer-1 (lines of equal value), levels -1, 9, 9 grid positions, 0 missing. "
                + "No line at levels -1, 9. Lowest value 0 at x 0 and y 0. Highest value 4 at x 2 and y 2.",
            prepared.Summary);

        // There is nothing to draw, but the layout still gives the axes.
        Assert.True(prepared.IsEmpty);
        Assert.Empty(SvgFile.Read(FixedTextLayout.Create(prepared).Picture).Lines);
    }

    [Fact]
    public void AGridWithoutValuesHasNoUsableRows()
    {
        var prepared = Prepare([.. Enumerable.Repeat(double.NaN, 9)], null);
        Assert.Equal(
            "No usable rows. X from -0.1 to 2.1. Y from -0.1 to 2.1. layer-1 (lines of equal value), no levels, 9 grid positions, 9 missing.",
            prepared.Summary);
        Assert.Equal(Enumerable.Range(0, 9), prepared.GetTable("layer-1").OmittedRows);
    }

    [Fact]
    public void NullChoosesLevelsAndAnEmptyArrayDrawsNone()
    {
        double[] values = [0, 1, 2, 1, 2, 3, 2, 3, 4];
        var automatic = Prepare(values, null);
        Assert.Equal([0.5, 1, 1.5, 2, 2.5, 3, 3.5], automatic.GetTable("layer-1").Values<double>("level").Distinct());
        Assert.Contains("levels 0.5, 1, 1.5, 2, 2.5, 3, 3.5,", automatic.Summary, StringComparison.Ordinal);

        var none = Prepare(values, []);
        Assert.Empty(none.GetTable("layer-1").Values<double>("level"));
        Assert.Contains("no levels,", none.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSummaryShortensManyLevelsAndKeepsCloseValuesApart()
    {
        var many = Prepare([0, 1, 2, 1, 2, 3, 2, 3, 4], [.. Enumerable.Range(1, 11).Select(i => i / 4.0)]);
        Assert.Contains("(lines of equal value), 11 levels from 0.25 to 2.75, 9 grid positions", many.Summary, StringComparison.Ordinal);

        // Four digits would show both values as 1000.
        var close = Prepare([1000.01, 1000.01, 1000.01, 1000.01, 1000.02, 1000.01, 1000.01, 1000.01, 1000.01], null);
        Assert.Contains("Lowest value 1000.01 at x 0 and y 0. Highest value 1000.02 at x 1 and y 1.", close.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void RoundingInACalculatedPointIsNoLossOfPrecision()
    {
        // In the first row 0.09 is at a share of 0.09 from 0 to 1. In the second it is at the same share from -0.18 to 2.82, but the
        // division rounds to the next double.
        var values = new ReadOnlyTensorSpan<double>([0, 1, -0.18, 2.82], [2, 2]);
        var panel = Panel.Create(Mark.Contours([0, 1], [0, 1], values, [0.09])).WithX(Axis.Linear(new Range<double>(-10, 10)));
        var prepared = Figure.Single(panel).Prepare(Token);
        var crossings = prepared.GetTable("layer-1").Values<double>("x").Order().ToArray();
        Assert.Equal([0.09, Math.BitIncrement(0.09)], crossings);

        var x = FixedTextLayout.Create(prepared).Panels[0].X!;
        Assert.Equal(x.ToPosition(crossings[0]), x.ToPosition(crossings[1]));
    }

    [Fact]
    public void AWideCellKeepsItsLinesApart()
    {
        // The value is x itself, so each line is at the x of its level.
        var wide = Mark.Contours((x, _) => x, new(-1e16, 1e16), new(0, 1), 2, 2, [-1, 0, 1]);
        var panel = Panel.Create(wide).WithX(Axis.Linear(new Range<double>(-2, 2)));
        var prepared = Figure.Single(panel).Prepare(Token);
        Assert.Equal([-1.0, -1, 0, 0, 1, 1], prepared.GetTable("layer-1").Values<double>("x"));

        var layout = FixedTextLayout.Create(prepared);
        var x = layout.Panels[0].X!;
        Assert.Equal(
            [x.ToPosition(-1), x.ToPosition(0), x.ToPosition(1)],
            SvgFile.Read(layout.Picture).Lines.Select(line => line[0].X).Distinct(), (a, b) => Math.Abs(a - b) < 0.001);

        var tiny = Mark.Contours((x, _) => x, new(1e-200, 1e200), new(0, 1), 2, 2, [1e-150]);
        Assert.Equal([1e-150, 1e-150], Figure.Single(Panel.Create(tiny)).Prepare(Token).GetTable("layer-1").Values<double>("x"));
    }

    [Fact]
    public void ADashedRidgeKeepsItsGaps()
    {
        Assert.Equal(Count([0, 0, 1, 1, 2, 2]), Count([0, 0, 1, 1, 0, 0]));

        // Counts the white pixels along the middle of the line at y = 1.
        static int Count(double[] values)
        {
            var layer = Mark.Contours([0, 1], [0, 1, 2], new ReadOnlyTensorSpan<double>(values, [3, 2]), [1]).WithDashes(LineDashes.Dashed);
            var layout = FixedTextLayout.Create(Figure.Single(Panel.Create(layer)).Prepare());
            var (x, y) = (layout.Panels[0].X!, layout.Panels[0].Y!);
            using var bitmap = layout.ToBitmap(cancellationToken: TestContext.Current.CancellationToken);
            var row = bitmap.GetRowSpan((int)y.ToPosition(1));
            var (left, right) = ((int)x.ToPosition(0) + 2, (int)x.ToPosition(1) - 2);
            var white = 0;
            for (var i = left; i < right; i++)
            {
                white += row[4 * i] == 255 && row[(4 * i) + 1] == 255 ? 1 : 0;
            }

            Assert.InRange(white, 10, right - left - 10);
            return white;
        }
    }

    [Fact]
    public void ACellBetweenNeighboringDoublesShowsItsLine()
    {
        double[] axis = [1, Math.BitIncrement(1)];
        var layer = Mark.Contours(axis, axis, new ReadOnlyTensorSpan<double>([1, 0, 0, 0], [2, 2]), [0.75]);
        var layout = FixedTextLayout.Create(Figure.Single(Panel.Create(layer)).Prepare(Token));
        var line = ReadLabeledLine(layout);
        var (x, y) = (layout.Panels[0].X!, layout.Panels[0].Y!);
        var (left, right) = (x.ToPosition(axis[0]), x.ToPosition(axis[1]));
        var (bottom, top) = (y.ToPosition(axis[0]), y.ToPosition(axis[1]));
        FixedTextLayout.CheckPoint(new(left + ((right - left) / 4), bottom), line[0]);
        FixedTextLayout.CheckPoint(new(left, bottom + ((top - bottom) / 4)), line[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LevelsThatShareAPlaceOnThePageAreReported(bool across)
    {
        // The crossings are at 1e-18 and 2e-18, and the axis goes from 0 to 1.
        var diagnostic = Assert.Single(FindProblems(Steep(1, 2), null));
        Assert.Equal(
            (PlotDiagnosticCode.PrecisionLoss, "layer-1", across ? "x" : "y", null),
            (diagnostic.Code, diagnostic.Layer, diagnostic.Channel, diagnostic.Row));
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, Assert.Single(FindProblems(Steep(-1, 0, 1, 2, 2e18), null)).Code);

        // The highest value is 0, which is the upper level. Its line is at 1, and the other one is 1e-18 before it.
        Assert.Single(FindProblems(Mark.Contours((x, y) => 1e18 * ((across ? x : y) - 1), new(0, 1), new(0, 1), 2, 2, [-1, 0]), null));

        // The same levels are apart on a narrow axis, and outside another one. A single level has nothing to meet.
        Assert.Empty(FindProblems(Steep(1, 2), new(0, 1e-17)));
        Assert.Empty(FindProblems(Steep(1, 2), new(0.5, 1)));
        Assert.Empty(FindProblems(Steep(1, 5e17), null));
        Assert.Empty(FindProblems(Steep(1), null));
        Assert.Empty(FindProblems(Steep(-1, 0, 1, 2e18), null));

        Layer Steep(params double[] levels) =>
            Mark.Contours((x, y) => 1e18 * (across ? x : y), new(0, 1), new(0, 1), 2, 2, levels);

        ImmutableArray<PlotDiagnostic> FindProblems(Layer layer, Range<double>? limits)
        {
            var panel = Panel.Create(layer);
            if (limits is { } range)
            {
                panel = across ? panel.WithX(Axis.Linear(range)) : panel.WithY(Axis.Linear(range));
            }

            _ = FigureLayout.Create(
                Figure.Single(panel).Prepare(), new(640, 480), new FixedTextMeasurer(), out var found, TestContext.Current.CancellationToken);
            return WithoutLabels(found);
        }
    }

    [Fact]
    public void AnIsolatedPeakCannotShareAPositionWithALine()
    {
        // The level -1 reaches the bottom edge just to the left of the peak at (1, 0).
        // Level 0 touches only that corner, so there is no second line.
        var values = new ReadOnlyTensorSpan<double>([-1e18, 0, -0.5, -0.5], [2, 2]);
        var layer = Mark.Contours([0, 1], [0, 1], values, [-1, 0]);
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);

        Assert.Equal([0.0], prepared.GetTable("layer-1").EmptyLevels);
        _ = FigureLayout.Create(prepared, new(640, 480), new FixedTextMeasurer(), out var problems, TestContext.Current.CancellationToken);
        Assert.Empty(WithoutLabels(problems));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALineCanLeaveTheCornerThroughTheNextCell(bool across)
    {
        // Level -1 reaches the edge just before 1. Level 0 touches the first cell only at 1,
        // but continues through the second cell. Transpose the grid to check both axes.
        double[] values = [-1e18, 0, 1, -0.5, -0.5, -0.5];
        var layer = across
            ? Mark.Contours([0, 1, 2], [0, 1], new ReadOnlyTensorSpan<double>(values, [2, 3]), [-1, 0])
            : Mark.Contours([0, 1], [0, 1, 2], new ReadOnlyTensorSpan<double>(values, [3, 2], [1, 3]), [-1, 0]);
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);

        Assert.Empty(prepared.GetTable("layer-1").EmptyLevels);
        _ = FigureLayout.Create(prepared, new(640, 480), new FixedTextMeasurer(), out var problems, TestContext.Current.CancellationToken);
        var warning = Assert.Single(WithoutLabels(problems));
        Assert.Equal((PlotDiagnosticCode.PrecisionLoss, across ? "x" : "y"), (warning.Code, warning.Channel));
    }

    [Theory]
    [InlineData(-0.5, true)]
    [InlineData(1, false)]
    public void ALineInADiagonalCellCountsOnlyAtTheSharedCorner(double above, bool shares)
    {
        // Only the lower left and upper right cells are complete. In the upper right cell,
        // level 0 either leaves (1, 1) or cuts across the far corner without reaching (1, 1).
        var values = Tensor([-0.5, -0.5, double.NaN, -1e18, 0, 1, double.NaN, above, -0.5]);
        var layer = Mark.Contours(_three, _three, values, [-1, 0]);
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);

        Assert.Empty(prepared.GetTable("layer-1").EmptyLevels);
        _ = FigureLayout.Create(prepared, new(640, 480), new FixedTextMeasurer(), out var problems, TestContext.Current.CancellationToken);
        Assert.Equal(shares, problems.Any(problem => problem.Code == PlotDiagnosticCode.PrecisionLoss && problem.Channel == "x"));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2e18, true)]
    public void ACornerInASaddleCountsOnlyWhenALineLeavesIt(double opposite, bool shares)
    {
        // The level 0 has a line at the opposite corner. It reaches (1, 0) only when the mean is at least 0.
        var values = new ReadOnlyTensorSpan<double>([-1e18, 0, opposite, -0.5], [2, 2]);
        var layer = Mark.Contours([0, 1], [0, 1], values, [-1, 0]);
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);

        Assert.Empty(prepared.GetTable("layer-1").EmptyLevels);
        _ = FigureLayout.Create(prepared, new(640, 480), new FixedTextMeasurer(), out var problems, TestContext.Current.CancellationToken);
        Assert.Equal(shares, problems.Any(problem => problem.Code == PlotDiagnosticCode.PrecisionLoss && problem.Channel == "x"));
    }

    [Fact]
    public void LevelsAreComparedOnlyBesideACompleteCell()
    {
        // Without one corner the only cell has no line, so no lines are close together.
        Assert.Single(FindProblems([0, 1e18, 0, 1e18]));
        Assert.Empty(FindProblems([0, 1e18, 0, double.NaN]));

        static ImmutableArray<PlotDiagnostic> FindProblems(double[] values)
        {
            var layer = Mark.Contours([0, 1], [0, 1], new ReadOnlyTensorSpan<double>(values, [2, 2]), [1, 2]);
            _ = FigureLayout.Create(
                Figure.Single(Panel.Create(layer)).Prepare(), new(640, 480), new FixedTextMeasurer(), out var found,
                TestContext.Current.CancellationToken);
            return WithoutLabels(found);
        }
    }

    [Theory]
    [InlineData(1.0004, 1.0003, "Highest value 1.0004 at")]
    // The highest value is not the level, although four digits would say so.
    [InlineData(0.99996, 1, "Highest value 0.99996 at")]
    [InlineData(1.00041, 0.5, "Highest value 1 at")]
    public void TheSummaryKeepsTheRangeOnItsSideOfTheLevels(double highest, double level, string expected)
    {
        var layer = Mark.Contours((x, _) => x, new(0, highest), new(0, 1), 2, 2, [level]);
        Assert.Contains(expected, Figure.Single(Panel.Create(layer)).Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void GridPositionsThatShareAPlaceOnThePageAreReported()
    {
        var tall = Axis.Linear(new Range<double>(-1e20, 1e20));
        var prepared = Figure.Single(Panel.Create(Mark.Contours(_three, _three, Tensor([0, 1, 2, 1, 2, 3, 2, 3, 4]), [2])).WithY(tall)).Prepare(Token);
        _ = FigureLayout.Create(
            prepared, new(1200, 800), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(
            (PlotDiagnosticCode.PrecisionLoss, "layer-1", "y", null),
            (diagnostic.Code, diagnostic.Layer, diagnostic.Channel, diagnostic.Row));
    }

    [Fact]
    public void TheLayerKeepsItsOwnCopyOfEveryInput()
    {
        double[] x = [0, 1, 2], y = [0, 1, 2], levels = [1.5], values = [0, 1, 2, 1, 2, 3, 2, 3, 4];
        var layer = Mark.Contours(x, y, Tensor(values), levels);
        var before = Write(layer);
        foreach (var array in (double[][])[x, y, levels, values])
        {
            Array.Clear(array);
        }

        Assert.Equal(before, Write(layer));
    }

    [Fact]
    public void LayersWithEqualGridsAndLevelsAreEqual()
    {
        double[] values = [0, 1, 2, 1, double.NaN, 3, 2, 3, 4];
        var layer = Mark.Contours(_three, _three, Tensor(values), [1, 2]);
        Assert.Equal(layer, Mark.Contours(_three, _three, Tensor(values), [1, 2]));
        Assert.Equal(layer.GetHashCode(), Mark.Contours(_three, _three, Tensor(values), [1, 2]).GetHashCode());
        Assert.NotEqual(layer, Mark.Contours(_three, _three, Tensor(values), [1, 3]));
        Assert.NotEqual(layer, Mark.Contours(_three, _three, Tensor(values)));
        Assert.NotEqual(layer, Mark.Contours(_three, _three, Tensor([0, 1, 2, 1, 2, 3, 2, 3, 4]), [1, 2]));
    }

    [Fact]
    public void AFunctionAndATensorOfItsResultsGiveEqualLayers()
    {
        var sampled = Mark.Contours((x, y) => x + (10 * y), new(0, 2), new(0, 1), 3, 2, [5]);
        var values = new ReadOnlyTensorSpan<double>([0, 1, 2, 10, 11, 12], [2, 3]);
        Assert.Equal(Mark.Contours(_three, [0, 1], values, [5]), sampled);
    }

    [Fact]
    public void InvalidInputNamesItsArgument()
    {
        double[] plane = [0, 1, 2, 1, 2, 3, 2, 3, 4];
        Assert.Throws<ArgumentNullException>("x", () => Mark.Contours(null!, _three, Tensor(plane)));
        Assert.Throws<ArgumentNullException>("y", () => Mark.Contours(_three, null!, Tensor(plane)));
        Assert.Throws<ArgumentException>("x", () => Mark.Contours([0, 0, 1], _three, Tensor(plane)));
        Assert.Throws<ArgumentException>("y", () => Mark.Contours(_three, [0, double.NaN, 1], Tensor(plane)));
        Assert.Throws<ArgumentException>("values", () => Mark.Contours(_three, [0, 1], Tensor(plane)));
        Assert.Throws<ArgumentException>("levels", () => Mark.Contours(_three, _three, Tensor(plane), [1, double.NaN]));
        Assert.Throws<ArgumentNullException>("function", () => Mark.Contours(null!, new(0, 1), new(0, 1), 2, 2));

        // A fault in the levels is found before the function runs.
        var calls = 0;
        Assert.Throws<ArgumentException>("levels", () => Mark.Contours((_, _) => ++calls, new(0, 1), new(0, 1), 2, 2, [2, 1]));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void ThePngHasInkOnTheLineOfTheSameLayout()
    {
        var layer = Mark.Contours(_three, _three, Tensor([0, 1, 2, 1, 2, 3, 2, 3, 4]), [2]).WithColor(new(255, 0, 0, 255)).WithLineWidth(4);
        var layout = FixedTextLayout.Create(Figure.Single(Panel.Create(layer)).Prepare(Token));
        var (x, y) = (layout.Panels[0].X!, layout.Panels[0].Y!);
        using var bitmap = layout.ToBitmap(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(IsRed(0.5, 1.5));
        Assert.True(IsRed(1.5, 0.5));
        Assert.False(IsRed(0.5, 0.5));

        bool IsRed(double left, double up)
        {
            // White has as much green as red.
            var pixel = bitmap.GetRowSpan((int)y.ToPosition(up)).Slice(4 * (int)x.ToPosition(left), 4);
            return pixel[1] == 0;
        }
    }

    // Lines that share a place have no room for labels either.
    private static ImmutableArray<PlotDiagnostic> WithoutLabels(ImmutableArray<PlotDiagnostic> diagnostics) =>
        [.. diagnostics.Where(diagnostic => diagnostic.Code != PlotDiagnosticCode.NotEnoughSpace)];

    /// <summary>Reads the two pieces of the only line, which is open, without the gap for its label.</summary>
    private static PointD[] ReadLabeledLine(PlotLayout layout)
    {
        var pieces = SvgFile.Read(layout.Picture).Lines;
        Assert.Equal(2, pieces.Length);
        return [.. pieces[0], .. pieces[1]];
    }

    private static IEnumerable<PlacedLabel> Levels(PlotLayout layout) => layout.Labels.Where(label => label.Role == LabelRole.Level);

    private static PointD Center(PlacedLabel label) => new(label.Box.X + (label.Box.Width / 2), label.Box.Y + (label.Box.Height / 2));

    // As in ContourTests. The lowest value is at a slope of 1/2 and an intercept of 0.
    private static double FitError(double slope, double intercept)
    {
        var (a, b, c) = (intercept - slope + 1, intercept - 1, intercept + slope);
        return Math.Sqrt(((a * a) + (b * b) + (c * c)) / 3);
    }

    private static ReadOnlyTensorSpan<double> Tensor(double[] values) => new(values, [3, 3]);

    private static PreparedFigure Prepare(double[] values, double[]? levels) =>
        Figure.Single(Panel.Create(Mark.Contours(_three, _three, Tensor(values), levels))).Prepare();

    private static string Write(Layer layer) => SvgFile.Write(FixedTextLayout.Create(Figure.Single(Panel.Create(layer)).Prepare()).Picture);
}
