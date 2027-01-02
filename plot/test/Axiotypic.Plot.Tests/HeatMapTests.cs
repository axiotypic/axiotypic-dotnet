// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot.Raster;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

/// <summary>Reads the colors of cells from the pixels, and checks which cell each number goes to.</summary>
/// <remarks>
/// The colors that the tests expect are stops of the default scales, as <c>plot/eng/ColorStops.cs</c> lists them. With 17 stops
/// from -1 to 1, each eighth of a unit has a stop.
/// </remarks>
public class HeatMapTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const int PixelsPerUnit = 2;

    private static readonly FixedTextMeasurer _text = new();
    private static readonly string[] _terms = ["Autumn", "Spring", "Summer"];
    private static readonly string[] _schools = ["Ash", "Bridge", "Castle"];
    private static readonly double[] _change = [-1, -0.25, 0.5, 0, double.NaN, 0.75, 0.25, 0.5, 1];
    private static readonly ColorScale _aroundZero = ColorScale.Around(0);

    [Theory]
    [InlineData(PlotTheme.Light, "003A69 5C7C9E 9E4C10 919191 - 803900 9B7059 9E4C10 602900")]
    [InlineData(PlotTheme.Dark, "BEDDFF 718BA7 DB9269 6F6F6F - FFAA7A A5816E DB9269 FFD0B7")]
    public void EachCellHasTheColorOfItsNumber(PlotTheme theme, string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var layout = Layout(Figure.Single(Panel.Create(Change()).WithColorScale(_aroundZero)).WithTheme(theme));
        using var page = Render(layout);
        var cells = CellCenters(layout.Panels[0], 3, 3);

        foreach (var (center, color) in cells.Zip(expected.Split(' ')))
        {
            if (color != "-")
            {
                Assert.Equal(color, Hex(page.At(center)));
            }
        }
    }

    [Fact]
    public void ATickOfTheBarHasTheColorOfACellWithItsNumber()
    {
        var layout = Layout(Figure.Single(Panel.Create(Change()).WithColorScale(_aroundZero)));
        using var page = Render(layout);
        var cells = CellCenters(layout.Panels[0], 3, 3);
        var ticks = layout.Labels.Where(label => label.Role == LabelRole.ColorTick).ToArray();
        var compared = 0;
        foreach (var tick in ticks)
        {
            var value = double.Parse(tick.Text, CultureInfo.InvariantCulture);
            var cell = Array.IndexOf(_change, value);
            if (cell < 0)
            {
                continue;
            }

            // The bar ends at the outer ticks, so read a little inside it. A level is less than two units high.
            var inward = value == 1 ? 1 : value == -1 ? -1 : 0;
            var onBar = new PointD(tick.Box.X - 12, tick.Box.Y + (tick.Box.Height / 2) + inward);
            AssertClose(page.At(cells[cell]), page.At(onBar));
            compared++;
        }

        Assert.True(compared >= 4, $"Only {compared} ticks have a cell with their number.");
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void AMissingCellLooksLikeItsKeyAndNoNumber(PlotTheme theme)
    {
        var scale = _aroundZero.WithMissingLabel("No test");
        var layout = Layout(Figure.Single(Panel.Create(Change()).WithColorScale(scale)).WithTheme(theme));
        using var page = Render(layout);
        var key = Assert.Single(layout.Labels, label => label.Role == LabelRole.ColorMissing);
        Assert.Equal("No test", key.Text);

        // Both areas have the same few colors, which are the page and its lines. The sample ends left of its label.
        var cell = ColorsAround(page, CellCenters(layout.Panels[0], 3, 3)[4], 7, 4);
        var sample = ColorsAround(page, new(key.Box.X - 13, key.Box.Y + (key.Box.Height / 2)), 7, 4);
        var background = page.At(new(1, 1));
        Assert.Contains(background, cell.Keys);
        Assert.True(cell.Count > 1, "The cell has no lines.");
        Assert.Equal(Share(cell, background), Share(sample, background), 0.08);

        // Every color is gray here, and the lines are not one of the colors of the scale.
        var zero = ColorsAround(page, CellCenters(layout.Panels[0], 3, 3)[3], 7, 4);
        Assert.Single(zero);
        Assert.NotEqual(background, zero.Keys.Single());

        static double Share(Dictionary<Rgba32, int> colors, Rgba32 color) =>
            colors.GetValueOrDefault(color) / (double)colors.Values.Sum();
    }

    [Fact]
    public void WithoutAMissingCellTheBarHasNoKey()
    {
        var full = Mark.HeatMap(["a", "b"], ["c"], new ReadOnlyTensorSpan<int>([0, 1], [1, 2]));

        Assert.DoesNotContain(Layout(Figure.Single(Panel.Create(full))).Labels, label => label.Role == LabelRole.ColorMissing);
    }

    [Fact]
    public void AMatrixHasARowForEachYAndAColumnForEachX()
    {
        // Every second number of each row of the storage, so the view has gaps in both directions.
        int[] storage = [1, -1, 2, -1, 3, -1, 4, -1, 5, -1, 6, -1];
        var view = new ReadOnlyTensorSpan<int>(storage, [2, 3], [6, 2]);
        var table = Prepare(Mark.HeatMap(["a", "b", "c"], ["first", "second"], view)).GetTable("layer-1");
        storage.AsSpan().Clear();

        Assert.Equal(["x", "y", "value"], table.Names);
        Assert.Equal(["a", "b", "c", "a", "b", "c"], table.Values<string>("x"));
        Assert.Equal(["first", "first", "first", "second", "second", "second"], table.Values<string>("y"));
        Assert.Equal([1, 2, 3, 4, 5, 6], table.Values<int>("value"));
        Assert.Equal([0, 1, 2, 3, 4, 5], table.SourceRows.Select(rows => rows.Single()));
    }

    [Fact]
    public void TheFirstRowIsAtTheTopUntilTheAxisIsReversed()
    {
        var heatMap = Change();
        Assert.Equal(["Ash", "Bridge", "Castle"], FromTheTop(Panel.Create(heatMap)));
        Assert.Equal(["Castle", "Bridge", "Ash"], FromTheTop(Panel.Create(heatMap).WithY(Axis.Category().Reverse())));

        // Another mark keeps its first category at the bottom.
        Assert.Equal(["Castle", "Bridge", "Ash"], FromTheTop(Panel.Create(Mark.Points([1, 2, 3], _schools)).WithY(Axis.Category())));

        static IEnumerable<string> FromTheTop(Panel panel) => Layout(Figure.Single(panel)).Labels
            .Where(label => label.Role == LabelRole.YTick).OrderBy(label => label.Box.Y).Select(label => label.Text);
    }

    [Fact]
    public void ReversedAxesMoveTheCellsWithTheirLabels()
    {
        var panel = Panel.Create(Change()).WithColorScale(_aroundZero)
            .WithX(Axis.Category().Reverse()).WithY(Axis.Category().Reverse());
        var layout = Layout(Figure.Single(panel));
        using var page = Render(layout);
        var area = layout.Panels[0].PlotArea;

        // The cell at the top right is now Autumn at Castle.
        Assert.Equal("9B7059", Hex(page.At(new(area.Right - (area.Width / 6), area.Y + (area.Height / 6)))));
        Assert.Equal("003A69", Hex(page.At(new(area.Right - (area.Width / 6), area.Bottom - (area.Height / 6)))));
    }

    [Fact]
    public void APanelThatSharesTheRowsTakesTheirDirection()
    {
        var beside = Panel.Create(Mark.Points([1, 2, 3], _schools)).WithY(Axis.Category());
        var layout = Layout(Figure.Grid(1, 2, beside, Panel.Create(Change())).WithSharedY());

        Assert.All(layout.Panels, panel => Assert.True(panel.Y!.ToPosition(0) < panel.Y.ToPosition(2)));
        Assert.All(layout.Panels, panel => Assert.True(panel.Y!.IsReversed));
    }

    [Fact]
    public void LongDataLeavesCellsOutAndKeepsItsRows()
    {
        // Ash has no Spring. The row without a school belongs to no cell.
        string?[] schools = ["Bridge", "Ash", null, "Bridge"];
        string[] terms = ["Spring", "Autumn", "Autumn", "Autumn"];
        int?[] values = [3, 0, 9, null];
        var layer = Mark.HeatMap(Column.Copy(terms), Column.FromSeries(new Series<string>(schools!)), Column.FromNullable(values));
        var figure = Prepare(layer);
        var table = figure.GetTable("layer-1");

        Assert.Equal(["Spring", "Autumn", "Spring", "Autumn"], table.Values<string>("x"));
        Assert.Equal(["Bridge", "Bridge", "Ash", "Ash"], table.Values<string>("y"));
        Assert.Equal([true, false, false, true], table.Present("value"));
        Assert.Equal(["3", "0"], [table.ExactValues("value")[0], table.ExactValues("value")[3]]);
        Assert.Equal([[0], [3], [], [1]], table.SourceRows.Select(rows => rows.ToArray()));
        Assert.Equal([2], table.OmittedRows);

        // The 9 is in no cell, so it does not stretch the scale.
        Assert.Contains("Colors show values from 0 to 3, in order from low to high.", figure.Summary, StringComparison.Ordinal);
        Assert.Contains(
            "layer-1 (heat map), 2 rows and 2 columns of cells, 2 without a value, 1 omitted.", figure.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ADeclaredCategoryHasCellsEvenIfNoRowUsesIt()
    {
        var levels = new Series<int>([40, 10], "stage", CategorySet.CreateOrdered(10, 40, 70));
        var table = Prepare(Mark.HeatMap(Column.FromSeries(levels), Column.Copy(["a", "a"]), Column.Copy([1, 2]))).GetTable("layer-1");

        Assert.Equal([10, 40, 70], table.Values<int>("x"));
        Assert.Equal([[1], [0], []], table.SourceRows.Select(rows => rows.ToArray()));
    }

    [Theory]
    [InlineData("x", false)]
    [InlineData("y", false)]
    [InlineData("x", true)]
    [InlineData("y", true)]
    public void AnInfiniteCategoryIsAProblemEvenIfNoRowUsesIt(string channel, bool observed)
    {
        // The table would need the infinite category as an exact key.
        double[] keys = observed ? [0, double.PositiveInfinity] : [0];
        var categories = Column.FromSeries(new Series<double>(keys).WithCategories(CategorySet.CreateOrdered(0, double.PositiveInfinity)));
        var names = Column.Copy(Enumerable.Repeat("a", keys.Length).ToArray());
        var numbers = Column.Copy(Enumerable.Range(1, keys.Length).ToArray());
        var layer = channel == "x"
            ? Mark.HeatMap(categories, names, numbers)
            : Mark.HeatMap(names, categories, numbers);

        var problem = Assert.Single(Problems(layer));

        Assert.Equal(PlotDiagnosticCode.InvalidData, problem.Code);
        Assert.Equal("layer-1", problem.Layer);
        Assert.Equal(channel, problem.Channel);
        Assert.Equal(observed ? 1 : null, problem.Row);
    }

    [Fact]
    public void TwoRowsForOneCellAreAProblem()
    {
        var problem = Assert.Single(Problems(Mark.HeatMap(["a", "b", "a"], ["c", "c", "c"], [1, 2, 1])));

        Assert.Equal((PlotDiagnosticCode.InvalidData, "layer-1", 2), (problem.Code, problem.Layer, problem.Row));
        Assert.Equal("Rows 0 and 2 of layer 'layer-1' have the same labels. Give one number per cell.", problem.Message);
    }

    [Fact]
    public void TwoEqualLabelsOfAMatrixAreAProblem()
    {
        var problem = Assert.Single(Problems(Mark.HeatMap(["a", "a"], ["b"], new ReadOnlyTensorSpan<int>([1, 2], [1, 2]))));

        Assert.Equal((PlotDiagnosticCode.InvalidData, "x", 1), (problem.Code, problem.Channel, problem.Row));
        Assert.Equal("Give each column of a matrix its own label. 'a' comes twice.", problem.Message);
    }

    [Fact]
    public void AnInfiniteNumberAndTextAreProblems()
    {
        var infinite = Assert.Single(Problems(Mark.HeatMap(["a", "b"], ["c", "c"], [1, double.PositiveInfinity])));
        Assert.Equal((PlotDiagnosticCode.InvalidData, 1), (infinite.Code, infinite.Row));

        // The problem names the caller's row, although the cell comes first in the table.
        var moved = Problems(Mark.HeatMap(
            Column.FromSeries(new Series<string>(["b", "a"], "x", CategorySet.CreateOrdered("a", "b"))),
            Column.Copy(["c", "c"]),
            Column.Copy([1, double.NegativeInfinity])));
        Assert.Equal(1, Assert.Single(moved).Row);

        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(Problems(Mark.HeatMap(["a"], ["b"], ["c"]))).Code);
    }

    [Fact]
    public void AMatrixOfAnotherShapeIsRefused()
    {
        int[] six = [1, 2, 3, 4, 5, 6];
        Assert.Equal("values", Assert.Throws<ArgumentException>(() => Mark.HeatMap(["a", "b"], ["c", "d", "e"], new ReadOnlyTensorSpan<int>(six, [2, 3]))).ParamName);
        Assert.Equal("values", Assert.Throws<ArgumentException>(() => Mark.HeatMap(["a"], ["b"], new ReadOnlyTensorSpan<int>(six))).ParamName);
        Assert.Equal("y", Assert.Throws<ArgumentException>(() => Mark.HeatMap(["a", "b"], ["c", null!, "e"], new ReadOnlyTensorSpan<int>(six, [3, 2]))).ParamName);
        Assert.Equal("x", Assert.Throws<ArgumentException>(() => Mark.HeatMap([1, double.NaN], [1, 2, 3], new ReadOnlyTensorSpan<int>(six, [3, 2]))).ParamName);
        Assert.Throws<ArgumentException>(() => Mark.HeatMap(["a"], ["b", "c"], [1]));
        Assert.Throws<ArgumentException>(() => Mark.HeatMap(["a", "b"], ["b", "c"], [1]));
    }

    [Fact]
    public void AHeatMapHasALimitedNumberOfCells()
    {
        // 1,025 rows with their own labels name 1,025 × 1,025 cells, and 1,024 rows name as many as are allowed.
        Assert.Empty(Problems(Diagonal(1024)));
        var problem = Assert.Single(Problems(Diagonal(1025)));
        Assert.Equal(PlotDiagnosticCode.InvalidData, problem.Code);
        Assert.Equal("Layer 'layer-1' has 1025 columns and 1025 rows. A heat map can have 1048576 cells.", problem.Message);

        // A view that repeats one number can be larger than any array.
        var labels = Enumerable.Range(0, 1025).ToArray();
        Assert.Throws<ArgumentException>(() => Mark.HeatMap(labels, labels, new ReadOnlyTensorSpan<int>([1], [1025, 1025], [0, 0])));

        static Layer Diagonal(int count)
        {
            var labels = Enumerable.Range(0, count).ToArray();
            return Mark.HeatMap(labels, labels, labels);
        }
    }

    [Fact]
    public void AnEmptyHeatMapHasNoCells()
    {
        var figure = Prepare(Mark.HeatMap<string, string, double>([], [], []));

        Assert.Equal(0, figure.GetTable("layer-1").Columns[0].Length);
        Assert.Contains("0 rows and 0 columns of cells.", figure.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void PanelsWithOneScaleGiveOneNumberOneColor()
    {
        var points = Panel.Create(Mark.Points([0, 1, 2], [0, 1, 2]).WithColorValues([-1, double.NaN, 0.5]).WithMarkerSize(12));
        var layout = Layout(Figure.Grid(1, 2, Panel.Create(Change()), points).WithSharedColorScale());
        using var page = Render(layout);
        var cells = CellCenters(layout.Panels[0], 3, 3);
        var place = layout.Panels[1];

        Assert.Equal(page.At(cells[0]), page.At(new(place.X!.ToPosition(0), place.Y!.ToPosition(0))));
        Assert.Equal(page.At(cells[2]), page.At(new(place.X.ToPosition(2), place.Y.ToPosition(2))));

        // A missing point and a missing cell look different, and one key explains both.
        Assert.Single(layout.Labels, label => label.Role == LabelRole.ColorMissing);
    }

    [Fact]
    public void ANumberOutsideTheLimitsHasTheColorOfTheLimit()
    {
        var scale = ColorScale.Around(0.0, new Range<double>(-0.25, 0.25));
        var prepared = Figure.Single(Panel.Create(Change()).WithColorScale(scale)).Prepare(Token);
        var layout = Layout(Figure.Single(Panel.Create(Change()).WithColorScale(scale)));
        using var page = Render(layout);
        var cells = CellCenters(layout.Panels[0], 3, 3);

        Assert.Equal("003A69", Hex(page.At(cells[1])));
        Assert.Equal("003A69", Hex(page.At(cells[0])));
        Assert.Equal("602900", Hex(page.At(cells[8])));
        Assert.Contains("1 without a value, 1 below the color limits, 4 above the color limits.", prepared.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void NoPageShowsBetweenCells()
    {
        // 7 columns do not divide the width into whole pixels. All cells have one color, so any other shows a gap.
        var labels = Enumerable.Range(0, 7).ToArray();
        var ones = Enumerable.Repeat(1, 49).ToArray();
        ones[0] = 0;
        var layout = Layout(Figure.Single(Plots.HeatMap(labels, labels, new ReadOnlyTensorSpan<int>(ones, [7, 7]))));
        using var page = Render(layout);
        var area = layout.Panels[0].PlotArea;
        var y = area.Bottom - (area.Height / 14);

        var colors = Enumerable.Range(2, (int)(area.Width * PixelsPerUnit) - 4)
            .Select(pixel => page.At(new(area.X + (pixel / (double)PixelsPerUnit), y))).Distinct();
        Assert.Equal("00294C", Hex(Assert.Single(colors)));
    }

    [Theory]
    [InlineData(PlotTheme.Light, 1.0)]
    [InlineData(PlotTheme.Dark, 1.0)]
    [InlineData(PlotTheme.Light, 0.3)]
    [InlineData(PlotTheme.Dark, 0.3)]
    public void EachLabelContrastsWithItsCell(PlotTheme theme, double opacity)
    {
        // A cell for each of 17 steps of both scales. WCAG 2.2 asks for 4.5 to 1 in text of this size.
        var labels = Enumerable.Range(0, 17).ToArray();
        foreach (var scale in new[] { ColorScale.LowToHigh(), ColorScale.Around(8) })
        {
            var heatMap = Mark.HeatMap(labels, ["a"], new ReadOnlyTensorSpan<int>(labels, [1, 17])).WithOpacity(opacity).WithCellLabels();
            var text = new InkRecorder();
            var layout = Layout(Figure.Single(Panel.Create(heatMap).WithColorScale(scale)).WithTheme(theme), new(1000, 200), text);
            using var page = Render(layout);
            var inks = text.Drawn.Where(drawn => drawn.Role == LabelRole.Cell).ToDictionary(drawn => drawn.Text, drawn => drawn.Ink);
            var cells = CellCenters(layout.Panels[0], 1, 17);

            // Read the cell above its label.
            var area = layout.Panels[0].PlotArea;
            Assert.All(labels, label =>
            {
                var cell = page.At(new(cells[label].X, area.Y + 10));
                var ink = inks[label.ToString(CultureInfo.InvariantCulture)];
                Assert.True(ink == Colors.Black || ink == Colors.White, $"The label is {ink}.");
                Assert.True(Contrast(ink, cell) >= 4.5, $"The contrast of {ink} with {cell} is {Contrast(ink, cell)}.");
            });
        }
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void EachLabelContrastsWithTheHeatMapBehindItsCell(PlotTheme theme)
    {
        // The ends of the scale need different inks, and the layer behind has the ends the other way round.
        string[] columns = ["a", "b"];
        foreach (var behind in new[] { 1.0, 0.6 })
        {
            foreach (var opacity in new[] { 0.2, 0.5, 0.8 })
            {
                var first = Mark.HeatMap(columns, ["r"], new ReadOnlyTensorSpan<int>([0, 1], [1, 2])).WithOpacity(behind);
                var second = Mark.HeatMap(columns, ["r"], new ReadOnlyTensorSpan<int>([1, 0], [1, 2])).WithOpacity(opacity).WithCellLabels();
                AssertLabelsContrast(Figure.Single(Panel.Create(first, second)).WithTheme(theme), 2);
            }
        }
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void EachLabelContrastsWithOtherMarksBehindItsCell(PlotTheme theme)
    {
        string[] columns = ["a", "b"];
        Layer Cells(params double[] values) => Mark.HeatMap(columns, ["r"], new ReadOnlyTensorSpan<double>(values, [1, 2]));
        Layer[] behind =
        [
            Mark.Points(columns, ["r", "r"]).WithMarkerSize(16).WithColor(theme == PlotTheme.Light ? Colors.Black : Colors.White),
            Cells(double.NaN, double.NaN),
            Cells(1, 0).WithCellLabels(),
        ];
        foreach (var (i, layer) in behind.Index())
        {
            var panel = Panel.Create(layer, Cells(0, 1).WithOpacity(0.2).WithCellLabels()).WithX(Axis.Category()).WithY(Axis.Category());
            AssertLabelsContrast(Figure.Single(panel).WithTheme(theme), 2, i == 2 ? 2 : 0);
        }
    }

    [Fact]
    public void LabelsHaveTheSameNumberOfDecimalPlaces()
    {
        Assert.Equal(["-1.00", "-0.25", "0.50", "0.00", "0.75", "0.25", "0.50", "1.00"], CellTexts(Change().WithCellLabels()));
        Assert.Equal(["-1.0", "-0.3", "0.5", "0.0", "0.8", "0.3", "0.5", "1.0"], CellTexts(Change().WithCellLabels(TickFormat.Fixed(1))));

        // No label without a request.
        Assert.Empty(CellTexts(Change()));

        // Whole numbers stay whole, and calculated ones get three digits of the largest.
        Assert.Equal(["7", "12345"], CellTexts(Row(7, 12345).WithCellLabels()));
        Assert.Equal(["0.333", "0.667"], CellTexts(Row(1 / 3.0, 2 / 3.0).WithCellLabels()));
        Assert.Equal(["33.3", "-66.7"], CellTexts(Row(100 / 3.0, -200 / 3.0).WithCellLabels()));
        Assert.Equal(["0", "0"], CellTexts(Row(0.0, 0.0).WithCellLabels()));
    }

    [Fact]
    public void TinyNumbersHaveAnExponentLikeTheColorBar()
    {
        Assert.Equal(["1e-32", "2e-32"], CellTexts(Row(1e-32, 2e-32).WithCellLabels()));
        Assert.Equal(["-1.25e-32", "0", "3.3e-33"], CellTexts(Row(-1.25e-32, 0, 1e-32 / 3).WithCellLabels()));
        Assert.Equal(["5e-324", "1e-323"], CellTexts(Row(double.Epsilon, 2 * double.Epsilon).WithCellLabels()));

        // Without an exponent, a number can have up to 28 decimal places.
        Assert.Equal([$"0.{new string('0', 27)}1"], CellTexts(Row(1e-28).WithCellLabels()));
        Assert.Equal(["1e-29"], CellTexts(Row(1e-29).WithCellLabels()));

        // A caller's own format rounds as it always does.
        Assert.Equal(["0.00", "0.00"], CellTexts(Row(1e-32, 2e-32).WithCellLabels(TickFormat.Fixed(2))));

        var culture = (CultureInfo)CultureInfo.GetCultureInfo("de-DE").Clone();
        culture.NumberFormat.NegativeSign = "\u2212";
        var layout = Figure.Single(Panel.Create(Row(-1.25e-32, 2e-32).WithCellLabels())).Prepare(Token).Layout(
            new(600, 400), new TextStyle(DejaVuSans.Regular, 12), culture, TestContext.Current.CancellationToken);
        Assert.Equal(
            ["\u22121,25e\u221232", "2e\u221232"],
            layout.Labels.Where(label => label.Role == LabelRole.Cell).Select(label => label.Text));
    }

    [Fact]
    public void CellsRefuseDatesAndTimes()
    {
        TickFormat[] formats = [TickFormat.Year, TickFormat.MonthAndYear, TickFormat.Date, TickFormat.Time, TickFormat.DateAndTime];
        Assert.All(formats, format => Assert.Throws<ArgumentException>(nameof(format), () => Change().WithCellLabels(format)));
    }

    [Fact]
    public void LabelsUseTheCultureOfTheLayout()
    {
        var layout = Figure.Single(Panel.Create(Row(0.5, 1.5).WithCellLabels())).Prepare(Token).Layout(
            new(600, 400), new TextStyle(DejaVuSans.Regular, 12), CultureInfo.GetCultureInfo("de-DE"), TestContext.Current.CancellationToken);

        Assert.Equal(["0,5", "1,5"], layout.Labels.Where(label => label.Role == LabelRole.Cell).Select(label => label.Text));
    }

    [Fact]
    public void ALabelThatDoesNotFitIsLeftOutWithOneWarning()
    {
        // With six units to a letter, "1" needs 10 units and the long number needs 46.
        var labels = Enumerable.Range(0, 12).ToArray();
        var numbers = Enumerable.Repeat(1, 12).ToArray();
        (numbers[3], numbers[4]) = (1000000, 2000000);
        var layer = Mark.HeatMap(labels, ["a"], new ReadOnlyTensorSpan<int>(numbers, [1, 12])).WithCellLabels();
        var layout = FigureLayout.Create(Figure.Single(Panel.Create(layer)).Prepare(Token), new(460, 300), _text, out var problems,
            TestContext.Current.CancellationToken);

        Assert.NotNull(layout);
        Assert.Equal(Enumerable.Repeat("1", 10), layout.Labels.Where(label => label.Role == LabelRole.Cell).Select(label => label.Text));
        var problem = Assert.Single(problems);
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "layer-1"), (problem.Code, problem.Layer));
        Assert.StartsWith("No room for the numbers in 2 cells of layer 'layer-1'.", problem.Message, StringComparison.Ordinal);

        // Each label stays in its own cell.
        var area = layout.Panels[0].PlotArea;
        Assert.All(layout.Labels.Where(label => label.Role == LabelRole.Cell), label =>
        {
            var place = (label.Box.X - area.X) / (area.Width / 12);
            var end = (label.Box.Right - area.X) / (area.Width / 12);
            Assert.Equal(Math.Floor(place), Math.Floor(end));
        });
    }

    [Fact]
    public void EachCellHasTheNumberOfItsRowInTheTable()
    {
        var figure = Figure.Single(Panel.Create(Change()));
        var layout = Layout(figure);

        // Cells with one color share a shape. The missing cell has a fill and lines.
        var items = MarkReader.Read(layout.Picture).Items;
        Assert.Equal(Enumerable.Range(0, 9), items.Distinct().Order());
        Assert.Equal([4, 4], items.Where(item => item == 4));
    }

    [Fact]
    public void AHeatMapIsNoSeries()
    {
        // The points take the first series color, and only they are in the legend.
        var panel = Panel.Create(Change().WithTitle("Change"), Mark.Points(_terms, _schools).WithTitle("Visits"))
            .WithX(Axis.Category()).WithY(Axis.Category());
        var alone = Panel.Create(Mark.Points(_terms, _schools).WithTitle("Visits")).WithX(Axis.Category()).WithY(Axis.Category());
        var layout = Layout(Figure.Single(panel));

        Assert.Equal(["Visits"], layout.Labels.Where(label => label.Role == LabelRole.Legend).Select(label => label.Text));
        Assert.Equal(SymbolColors(Layout(Figure.Single(alone))), SymbolColors(layout));

        static IEnumerable<Rgba32?> SymbolColors(PlotLayout layout) => MarkReader.Read(layout.Picture).Symbols.Distinct();
    }

    [Fact]
    public void OtherMarksRefuseCellLabelsAndAHeatMapRefusesOneColor()
    {
        Assert.Throws<InvalidOperationException>(() => Mark.Points([1], [1]).WithCellLabels());
        Assert.Throws<InvalidOperationException>(() => Change().WithColor(Colors.Black));
        Assert.Throws<InvalidOperationException>(() => Change().WithColorValues([1]));
    }

    [Fact]
    public void EqualHeatMapsAreEqual()
    {
        Assert.Equal(Change(), Change());
        Assert.Equal(Change().WithCellLabels(), Change().WithCellLabels(TickFormat.Automatic));
        Assert.Equal(Panel.Create(Change()), Plots.HeatMap(_terms, _schools, new ReadOnlyTensorSpan<double>(_change, [3, 3])));
        Assert.Equal(Panel.Create(Mark.HeatMap(["a"], ["b"], [1])), Plots.HeatMap(["a"], ["b"], [1]));
        Assert.Equal(Plots.HeatMap(Column.Copy(["a"]), Column.Copy(["b"]), Column.Copy([1])), Plots.HeatMap(["a"], ["b"], [1]));

        Assert.NotEqual(Change(), Change().WithCellLabels());
        Assert.NotEqual(Change().WithCellLabels(), Change().WithCellLabels(TickFormat.Fixed(1)));
        Assert.NotEqual(Mark.HeatMap(["a"], ["b"], [1]), Mark.HeatMap(["a"], ["b"], [2]));
    }

    [Fact]
    public void TheContentTableKeepsEveryNumberAndSaysHowManyAreMissing()
    {
        var image = Assert.IsType<ImageBlock>(Assert.Single(Figure.Single(Panel.Create(Change())).ToContent(ContentOptions.Default).Blocks));
        var table = Assert.IsType<TableBlock>(Assert.Single(image.Data.Blocks));

        Assert.Equal(9, table.Rows.Length);
        Assert.Equal(["Autumn", "Ash", "-1"], table.Rows[0].Select(cell => cell.ToString()));
        Assert.Equal(["Autumn", "Bridge", "0"], table.Rows[3].Select(cell => cell.ToString()));
        Assert.Equal(["1 cell has no value."], table.Notes.Select(note => note.ToString()));
        Assert.NotEqual(table.Rows[3][2].ToString(), table.Rows[4][2].ToString());
    }

    [Fact]
    public void TheNameOfTheNumbersIsTheTitleOfTheBar()
    {
        var values = Column.FromSeries(new Series<double>([1, 2]).WithName("Rain (mm)"));
        var layout = Layout(Figure.Single(Plots.HeatMap(Column.Copy(["a", "b"]), Column.Copy(["c", "c"]), values)));

        Assert.Equal("Rain (mm)", Assert.Single(layout.Labels, label => label.Role == LabelRole.ColorTitle).Text);
    }

    private static Layer Change() => Mark.HeatMap(_terms, _schools, new ReadOnlyTensorSpan<double>(_change, [3, 3]));

    /// <summary>Draws one row of cells, and compares each label with every color around it that is not its own.</summary>
    private static void AssertLabelsContrast(Figure figure, int columns, int labelsBehind = 0)
    {
        var text = new InkRecorder { LabelsToFill = labelsBehind };
        var layout = Layout(figure, new(400, 200), text);
        using var page = Render(layout);
        var last = text.Drawn.Where(drawn => drawn.Role == LabelRole.Cell).TakeLast(columns).ToArray();
        Assert.Equal(columns, last.Length);
        var boxes = layout.Labels.Where(label => label.Role == LabelRole.Cell).TakeLast(columns).ToArray();
        Assert.All(Enumerable.Range(0, columns), i =>
        {
            // The recorder does not draw this label, so its box shows only what is behind it.
            var box = boxes[i].Box;
            var colors = ColorsAround(page, new(box.X + (box.Width / 2), box.Y + (box.Height / 2)), (box.Width / 2) - 1, (box.Height / 2) - 1);
            Assert.All(colors.Keys, color =>
                Assert.True(Contrast(last[i].Ink, color) >= 4.5, $"The contrast of {last[i].Ink} with {color} is {Contrast(last[i].Ink, color)}."));
        });
    }

    private static Layer Row<T>(params T[] values)
        where T : notnull =>
        Mark.HeatMap(Enumerable.Range(0, values.Length).ToArray(), ["a"], new ReadOnlyTensorSpan<T>(values, [1, values.Length]));

    private static IEnumerable<string> CellTexts(Layer layer) =>
        Layout(Figure.Single(Panel.Create(layer))).Labels.Where(label => label.Role == LabelRole.Cell).Select(label => label.Text);

    private static PreparedFigure Prepare(Layer layer) => Figure.Single(Panel.Create(layer)).Prepare();

    private static ImmutableArray<PlotDiagnostic> Problems(Layer layer) =>
        Figure.Single(Panel.Create(layer)).TryPrepare(out _, out var problems) ? [] : problems;

    private static PlotLayout Layout(Figure figure, SizeD? size = null, TextMeasurer? text = null)
    {
        var layout = FigureLayout.Create(
            figure.Prepare(), size ?? new(600, 400), text ?? _text, out var problems, TestContext.Current.CancellationToken);
        Assert.Empty(problems);
        return layout!;
    }

    // Divides the plot area evenly, without the code that places the cells.
    private static PointD[] CellCenters(PanelLayout panel, int rows, int columns)
    {
        var area = panel.PlotArea;
        return
        [
            .. from row in Enumerable.Range(0, rows)
               from column in Enumerable.Range(0, columns)
               select new PointD(area.X + (area.Width * (column + 0.5) / columns), area.Y + (area.Height * (row + 0.5) / rows)),
        ];
    }

    private static Dictionary<Rgba32, int> ColorsAround(Page page, PointD center, double across, double down)
    {
        var colors = new Dictionary<Rgba32, int>();
        for (var y = -down; y < down; y += 1.0 / PixelsPerUnit)
        {
            for (var x = -across; x < across; x += 1.0 / PixelsPerUnit)
            {
                var color = page.At(new(center.X + x, center.Y + y));
                colors[color] = colors.GetValueOrDefault(color) + 1;
            }
        }

        return colors;
    }

    private static string Hex(Rgba32 color) => $"{color.R:X2}{color.G:X2}{color.B:X2}";

    // The tick can lie between two levels, whose colors differ by a few units at most.
    private static void AssertClose(Rgba32 expected, Rgba32 actual)
    {
        Assert.InRange(actual.R, expected.R - 4, expected.R + 4);
        Assert.InRange(actual.G, expected.G - 4, expected.G + 4);
        Assert.InRange(actual.B, expected.B - 4, expected.B + 4);
    }

    // The contrast ratio at https://www.w3.org/TR/WCAG22/#dfn-contrast-ratio.
    private static double Contrast(Rgba32 first, Rgba32 second)
    {
        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

        static double Luminance(Rgba32 color) => (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

        static double Linear(byte component) =>
            component / 255.0 is var share && share <= 0.04045 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
    }

    private static Page Render(PlotLayout layout) =>
        new(layout.ToBitmap(PixelsPerUnit, TestContext.Current.CancellationToken));

    private sealed class Page : IDisposable
    {
        private readonly RasterBitmap _bitmap;
        private readonly byte[] _pixels;

        public Page(RasterBitmap bitmap)
        {
            _bitmap = bitmap;
            _pixels = new byte[bitmap.Width * bitmap.Height * 4];
            bitmap.CopyPixelsTo(_pixels, bitmap.Width * 4);
        }

        public Rgba32 At(PointD point)
        {
            var start = 4 * (((int)(point.Y * PixelsPerUnit) * _bitmap.Width) + (int)(point.X * PixelsPerUnit));
            return new(_pixels[start], _pixels[start + 1], _pixels[start + 2], _pixels[start + 3]);
        }

        public void Dispose() => _bitmap.Dispose();
    }

    /// <summary>Gives each letter six units and keeps the color of each label.</summary>
    private sealed class InkRecorder : TextMeasurer
    {
        public List<(LabelRole Role, string Text, Rgba32 Ink)> Drawn { get; } = [];

        /// <summary>The number of cell labels, from the first, to draw as solid boxes. The others are not drawn.</summary>
        public int LabelsToFill { get; init; }

        public override double Ascent => _text.Ascent;

        public override double Descent => _text.Descent;

        public override double Measure(string text) => _text.Measure(text);

        public override void Draw(PictureBuilder picture, PlacedLabel label, Rgba32 ink)
        {
            if (label.Role == LabelRole.Cell && Drawn.Count(drawn => drawn.Role == LabelRole.Cell) < LabelsToFill)
            {
                picture.FillRectangle(label.Box, ink);
            }

            Drawn.Add((label.Role, label.Text, ink));
        }
    }

    /// <summary>Lists the item numbers of the marks and the fills of the symbols.</summary>
    private sealed class MarkReader : PictureSink
    {
        public List<int> Items { get; } = [];

        public List<Rgba32?> Symbols { get; } = [];

        public static MarkReader Read(Picture picture)
        {
            var reader = new MarkReader();
            picture.Replay(reader);
            return reader;
        }

        public override void FillPath(Path2D path, Rgba32 color)
        {
        }

        public override void FillNumberedPath(Path2D path, ReadOnlySpan<int> items, Rgba32 color) => Items.AddRange(items);

        public override void DrawPath(Path2D path, Pen pen)
        {
        }

        public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline) => Symbols.Add(fill);

        public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip) => true;

        public override bool BeginNumberedPicture(Picture picture, Affine2D transform, RectD? clip, int item)
        {
            Items.Add(item);
            return true;
        }

        public override void EndPicture()
        {
        }
    }
}
