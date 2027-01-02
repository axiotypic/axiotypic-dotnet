// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class TextOverlapTests
{
    // Every character is 6 units wide, and a line is 10 units high.
    private static readonly FixedTextMeasurer _text = new();
    private static readonly SizeD _page = new(640, 480);
    private static readonly Axis _axis = Axis.Linear(new Range<int>(0, 10)).WithTicks([5]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TwoOverlappingLabelsAreBothDrawnWithOneWarningThatNamesTheirRows()
    {
        var layout = Layout(Mark.Text([2, 8, 2], [5, 5, 5], ["North", "Apart", "South"]).WithKey("names"));
        Assert.Equal(["North", "Apart", "South"], Texts(layout).Select(label => label.Text));

        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal(
            (PlotDiagnosticCode.OverlappingLabels, "panel-1", "names", "label", 2, "South"),
            (warning.Code, warning.Panel, warning.Layer, warning.Channel, warning.Row, warning.Label));
        Assert.Equal(("names", "label", 0, "North"), Other(warning));
        Assert.Contains("'South' in row 2 of layer 'names' overlaps the label 'North' in row 0 of the same layer", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SeparateLabelsGiveNoWarning()
    {
        // The labels are 30 units wide and 10 high. Each pair on one side or the other of a position is 2 units apart.
        var above = Mark.Text([2, 8], [5, 5], ["North", "South"]).WithTextPlacement(TextPlacement.Above, 1);
        Assert.Empty(Layout(above, above.WithTextPlacement(TextPlacement.Below, 1)).Diagnostics);
        Assert.Empty(Layout(above.WithTextPlacement(TextPlacement.Left, 1), above.WithTextPlacement(TextPlacement.Right, 1)).Diagnostics);
    }

    [Fact]
    public void RowsAreThoseOfTheSourceInEachLayer()
    {
        // The first row of each layer is left out.
        var first = Mark.Text([2, 2], [5, 5], [null, "North"]).WithKey("first");
        var second = Mark.Text([2, 2], [5, 5], [" ", "South"]).WithKey("second");
        var warning = Assert.Single(Layout(first, second).Diagnostics);
        Assert.Equal(("second", 1), (warning.Layer, warning.Row));
        Assert.Equal(("first", "label", 1, "North"), Other(warning));
        Assert.Contains("of layer 'first'", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(5, 0, TextPlacement.Below, "x")]
    [InlineData(0, 5, TextPlacement.Left, "y")]
    public void ALabelOverATickLabelNamesTheTick(int x, int y, TextPlacement placement, string channel)
    {
        foreach (var axis in new[] { _axis, Axis.Linear(new Range<int>(0, 20)).WithTicks([x == 0 ? y : x]) })
        {
            var layer = Mark.Text([x], [y], ["A"]).WithTextPlacement(placement).WithKey("names");
            var layout = Layout(Panel.Create(layer).WithX(axis).WithY(axis));
            var warning = Assert.Single(layout.Diagnostics);
            Assert.Equal((PlotDiagnosticCode.OverlappingLabels, "names", "label", 0), (warning.Code, warning.Layer, warning.Channel, warning.Row));
            Assert.Equal((null, channel, null, "5"), Other(warning));
            Assert.Contains($"the tick label '5' of the {channel} axis", warning.Message, StringComparison.Ordinal);
            Assert.Single(Texts(layout));
        }
    }

    [Fact]
    public void WarningsFollowTheLayersTheirRowsAndThenTheTicks()
    {
        // The plot area starts at the corner where both axes have a tick. The second layer covers the first one and both ticks.
        var axis = Axis.Linear(new Range<int>(0, 10)).WithTicks([0, 1]);
        var first = Mark.Text([0, 0], [0, 0], ["a", "b"]).WithTextPlacement(TextPlacement.Center).WithKey("first");
        var second = Mark.Text([0], [0], [new string('c', 4)]).WithTextPlacement(TextPlacement.Below, 0).WithKey("second");
        var panel = Panel.Create(first, second).WithX(axis).WithY(axis);
        Assert.Equal(
            [(1, "label", 0), (0, "label", 0), (0, "label", 1), (0, "x", null), (0, "y", null)],
            Layout(panel).Diagnostics.Select(warning => (warning.Row!.Value, warning.Overlapped!.Channel, warning.Overlapped.Row)));
    }

    [Theory]
    [InlineData(5, 10)]
    [InlineData(6, 11)]
    public void OnlyTheFirstTenOverlapsAreListed(int labels, int warnings)
    {
        // Five labels in one place have ten pairs, and six have fifteen.
        var layout = Layout(Stack(labels));
        Assert.Equal(labels, Texts(layout).Count());
        Assert.Equal(warnings, layout.Diagnostics.Length);
        Assert.Equal(
            [(1, 0), (2, 0), (2, 1), (3, 0), (3, 1), (3, 2), (4, 0), (4, 1), (4, 2), (4, 3)],
            layout.Diagnostics.Take(10).Select(warning => (warning.Row!.Value, warning.Overlapped!.Row!.Value)));

        if (warnings > 10)
        {
            var last = layout.Diagnostics[^1];
            Assert.Equal(
                (PlotDiagnosticCode.OverlappingLabels, "panel-1", null, "label", null),
                (last.Code, last.Panel, last.Layer, last.Channel, last.Row));
            Assert.Null(last.Overlapped);
            Assert.Contains("first 10 overlaps", last.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ThousandsOfLabelsInOnePlaceGiveElevenWarningsAndStillCheckTheEdges()
    {
        var stack = Stack(10_000).WithKey("stack");
        var layout = Layout(stack);
        Assert.Equal(11, layout.Diagnostics.Length);
        Assert.Equal(10_000, Texts(layout).Count());

        // A label that leaves the page stops the layout, and then there is no figure with overlaps to report.
        var wide = Mark.Text([5], [5], [new string('w', 200)]).WithKey("wide");
        var figure = Figure.Single(Panel.Create(stack, wide).WithX(_axis).WithY(_axis)).Prepare(Token);
        Assert.Null(FigureLayout.Create(figure, _page, _text, out var faults, Token));
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "wide"), (Assert.Single(faults).Code, faults[0].Layer));
    }

    [Fact]
    public void AStopEndsTheSearch()
    {
        // The caller stops the layout while the labels are measured.
        using var source = new CancellationTokenSource();
        var measured = 0;
        var text = new ObservedTextMeasurer(() =>
        {
            if (++measured == 5_000)
            {
                source.Cancel();
            }
        });
        var figure = Figure.Single(Panel.Create(Stack(10_000)).WithX(_axis).WithY(_axis)).Prepare(Token);
        var error = Assert.Throws<OperationCanceledException>(() => FigureLayout.Create(figure, _page, text, out _, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);

        // The search for overlaps also looks at the token, for the labels and for the ticks.
        var token = new CancellationToken(true);
        RectD[] boxes = [new(0, 0, 10, 10)];
        Assert.Throws<OperationCanceledException>(() => LabelOverlaps.Find(boxes, 1, 1, token));
        Assert.Throws<OperationCanceledException>(() => LabelOverlaps.Find(boxes, 0, 1, token));
    }

    [Fact]
    public void LabelsThatAreNotDrawnOverlapNothing()
    {
        var north = Mark.Text([2], [5], ["North"]);
        Assert.Empty(Layout(north, north.WithOpacity(0)).Diagnostics);
        Assert.Empty(Layout(north, Mark.Text([12], [5], ["Outside"])).Diagnostics);
        Assert.Single(Layout(north, north.WithOpacity(0.5)).Diagnostics);
    }

    [Fact]
    public void EachPanelOfASharedGridWithReversedAxesHasItsOwnWarnings()
    {
        var axis = Axis.Linear(new Range<int>(0, 10)).Reverse();
        var plain = Panel.Create(Mark.Text([2], [5], ["Alone"])).WithX(axis).WithY(axis);
        var stacked = Panel.Create(Stack(6)).WithX(axis).WithY(axis);
        var figure = Figure.Grid(2, 2, stacked, plain, null, stacked).WithSharedX().WithSharedY();
        var layout = FigureLayout.Create(figure.Prepare(Token), _page, _text, out var problems, Token);
        Assert.NotNull(layout);
        Assert.Equal(
            [("panel-1", 11), ("panel-4", 11)],
            problems.GroupBy(problem => problem.Panel!).Select(group => (group.Key, group.Count())));
        Assert.All(problems, problem => Assert.Equal(PlotDiagnosticCode.OverlappingLabels, problem.Code));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGridThatFailsListsOnlyItsErrors(bool crowdedFirst)
    {
        // Five labels in one place have ten overlaps, which would fill the message of the exception.
        var crowded = Panel.Create(Stack(5)).WithX(_axis).WithY(_axis);
        var failing = Panel.Create(Mark.Text([5], [5], [new string('w', 200)]).WithKey("wide")).WithX(_axis).WithY(_axis);
        var figure = crowdedFirst ? Figure.Grid(1, 2, crowded, failing) : Figure.Grid(1, 2, failing, crowded);
        var style = new TextStyle(DejaVuSans.Regular, 12);

        var error = Assert.Throws<PlotException>(() => figure.Prepare(Token).Layout(_page, style, CultureInfo.InvariantCulture, Token));
        var problem = Assert.Single(error.Diagnostics);
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "wide"), (problem.Code, problem.Layer));
        Assert.Equal(problem.Message, error.Message);
    }

    [Fact]
    public void AGridWhoseColorBarFailsListsOnlyThatError()
    {
        // Every panel fits, but the title of the shared bar is one word that is longer than the page is high.
        var crowded = Panel.Create(Stack(5)).WithX(_axis).WithY(_axis);
        var colored = Panel.Create(Mark.Points(Column.Copy([5]), Column.Copy([5])).WithColorValues([1])).WithX(_axis).WithY(_axis);
        var figure = Figure.Grid(1, 2, crowded, colored.WithColorScale(ColorScale.LowToHigh().WithTitle(new string('w', 200)))).WithSharedColorScale();
        Assert.Null(FigureLayout.Create(figure.Prepare(Token), _page, _text, out var faults, Token));
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "color"), (Assert.Single(faults).Code, faults[0].Channel));
    }

    [Fact]
    public void BoxesThatTouchOrHaveNoSizeDoNotOverlap()
    {
        var box = new RectD(10, 10, 20, 10);
        Assert.Empty(Find(box, new(30, 10, 20, 10), new(10, 20, 20, 10), new(30, 20, 5, 10)));
        Assert.Empty(Find(box, new(15, 12, 0, 5), new(15, 12, 5, 0)));
        Assert.Empty(Find(new(0, 0, 0, 0), new(0, 0, 0, 0)));
        Assert.Equal([(1, 0)], Find(box, new(29.99, 19.99, 20, 10)));

        static IEnumerable<(int, int)> Find(params RectD[] boxes) => LabelOverlaps.Find(boxes, boxes.Length, int.MaxValue, Token);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e-3)]
    [InlineData(1e9)]
    public void TheSearchFindsTheSamePairsAsAComparisonOfAllOfThem(double scale)
    {
        // Hundreds of labels share a few cells at the smallest scale. At the largest, the cells are much larger than the labels.
#pragma warning disable CA5394 // These numbers protect nothing. A fixed seed repeats the test.
        var random = new Random(1232);
        var boxes = Enumerable.Range(0, 400).Select(_ => new RectD(
            random.NextDouble() * 600 * scale, random.NextDouble() * 400 * scale, 1 + (random.NextDouble() * 60), 2 + (random.NextDouble() * 12))).ToArray();
#pragma warning restore CA5394

        // Some labels are close together on any page.
        for (var i = 1; i < boxes.Length; i += 7)
        {
            boxes[i] = new(boxes[i - 1].X + 1, boxes[i - 1].Y + 1, boxes[i].Width, boxes[i].Height);
        }

        // So are some of those that cannot move and some that can.
        const int Movable = 300;
        for (var i = Movable; i < boxes.Length; i += 9)
        {
            boxes[i] = new(boxes[i - Movable].X + 1, boxes[i - Movable].Y - 1, boxes[i].Width, boxes[i].Height);
        }

        var expected = new List<(int, int)>();
        for (var i = 0; i < Movable; i++)
        {
            foreach (var other in Enumerable.Range(0, i).Concat(Enumerable.Range(Movable, boxes.Length - Movable)))
            {
                var (a, b) = (boxes[i], boxes[other]);
                if (Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X) > 1e-6 && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y) > 1e-6)
                {
                    expected.Add((i, other));
                }
            }
        }

        Assert.True(expected.Count > 20);
        Assert.Contains(expected, pair => pair.Item2 >= Movable);
        Assert.Equal(expected, LabelOverlaps.Find(boxes, Movable, int.MaxValue, Token));
        Assert.Equal(expected.Take(5), LabelOverlaps.Find(boxes, Movable, 5, Token));
    }

    [Fact]
    public void BothLanguagesReportTheSameOverlaps()
    {
        int[] x = [5, 5, 5];
        int[] y = [0, 0, 9];
        string?[] labels = ["North", "South", "East"];
        var csharp = Figure.Single(Panel.Create(Mark.Text(x, y, labels).WithTextPlacement(TextPlacement.Below)).WithX(_axis).WithY(_axis));
        var layer = FSharp.Mark.withTextPlacement(TextPlacement.Below, 6, FSharp.Mark.text(x, y, labels));
        var fsharp = FSharp.Figure.single(FSharp.Panel.withX(_axis, FSharp.Panel.withY(_axis, FSharp.Panel.single(layer))));

        var style = new TextStyle(DejaVuSans.Regular, 12);
        var left = csharp.Prepare(Token).Layout(_page, style, CultureInfo.InvariantCulture, Token);
        var right = FSharp.Figure.tryLayout(_page, style, fsharp.Prepare(Token));
        Assert.True(right.IsOk);
        Assert.Equal([(0, "x"), (1, "label"), (1, "x")], left.Diagnostics.Select(warning => (warning.Row!.Value, warning.Overlapped!.Channel)));
        Assert.Equal(left.Diagnostics.Select(Describe), right.ResultValue.Diagnostics.Select(Describe));

        static object Describe(PlotDiagnostic d) => (d.Code, d.Message, d.Panel, d.Layer, d.Channel, d.Row, d.Label, Other(d));
    }

    private static Layer Stack(int count) =>
        Mark.Text(Enumerable.Repeat(5, count).ToArray(), Enumerable.Repeat(5, count).ToArray(), Enumerable.Repeat<string?>("North", count).ToArray());

    private static (string? Layer, string Channel, int? Row, string Label) Other(PlotDiagnostic warning)
    {
        var other = warning.Overlapped;
        Assert.NotNull(other);
        return (other.Layer, other.Channel, other.Row, other.Label);
    }

    private static PlotLayout Layout(params Layer[] layers) => Layout(Panel.Create(layers).WithX(_axis).WithY(_axis));

    private static PlotLayout Layout(Panel panel)
    {
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(), _page, _text, out var problems, Token);
        Assert.NotNull(layout);
        Assert.Equal(problems, layout.Diagnostics);
        return layout;
    }

    private static IEnumerable<PlacedLabel> Texts(PlotLayout layout) => layout.Labels.Where(label => label.Role == LabelRole.Text);

    private sealed class ObservedTextMeasurer(Action onMeasure) : TextMeasurer
    {
        public override double Ascent => _text.Ascent;

        public override double Descent => _text.Descent;

        public override double Measure(string text)
        {
            onMeasure();
            return _text.Measure(text);
        }
    }
}
