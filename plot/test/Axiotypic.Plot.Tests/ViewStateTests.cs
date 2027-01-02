// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Plot.Raster;
using Axiotypic.Testing;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;

namespace Axiotypic.Plot.Tests;

/// <summary>Selects, pans and zooms with a sequence of positions and keys, as an app would.</summary>
public class ViewStateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly SizeD _page = new(640, 480);

    private static readonly Axis _ten = Axis.Linear(new Range<int>(0, 10));

    [Fact]
    public void ThePointerAndTheKeysFindTheRowOfTheCallerAfterAnOmittedRow()
    {
        var view = View(Plots.Points([1, double.NaN, 3, 4], [5.5, 6, 7.25, 8]).WithX(_ten.WithTitle("Time")).WithY(_ten));
        var layout = FixedTextLayout.Create(view.VisibleFigure);

        var byPointer = view.SelectAt(layout, At(layout, 3, 7.25)).Selection;
        var byKeys = view.Apply(ViewAction.SelectNext).Apply(ViewAction.SelectNext).Selection;

        Assert.NotNull(byPointer);
        Assert.Equal(byPointer, byKeys);
        Assert.Equal(("panel-1", "layer-1", 2, null), (byPointer.Panel, byPointer.Layer, byPointer.Row, byPointer.Bin));
        Assert.Equal([2], byPointer.SourceRows);
        Assert.Equal(["x", "y"], byPointer.Names);
        Assert.Equal((3.0, 7.25), (byPointer.Value<double>("x"), byPointer.Value<double>("y")));
        Assert.Equal("panel-1, layer-1, row 2 (counted from 0): Time = 3, y = 7.25.", byPointer.ToString());
    }

    [Fact]
    public void TheNearestPointIsFirstAndTheTopOneWinsATie()
    {
        // Rows 0 and 2 of both layers have the same place. Row 1 is 5 units to the right of it.
        var panel = Plots.Points([5, 5.0, 5], [5, 5, 5]).Add(Mark.Points([5, 5.0, 5], [5, 5, 5]).WithKey("top")).WithX(_ten).WithY(_ten);
        var width = Assert.Single(FixedTextLayout.Create(View(panel).Figure).Panels).PlotArea.Width;
        var beside = 5 + (5 * 10 / width);
        var moved = Plots.Points([5, beside, 5], [5, 5, 5]).Add(Mark.Points([5, beside, 5], [5, 5, 5]).WithKey("top")).WithX(_ten).WithY(_ten);
        var view = View(moved);
        var layout = FixedTextLayout.Create(view.VisibleFigure);

        var items = layout.FindItems(At(layout, 5, 5));

        Assert.Equal(
            [("top", 2), ("top", 0), ("layer-1", 2), ("layer-1", 0), ("top", 1), ("layer-1", 1)],
            items.Select(item => (item.Layer, item.Row!.Value)));
        Assert.Equal(items[0], view.SelectAt(layout, At(layout, 5, 5)).Selection);
        // An app can offer the marks underneath.
        Assert.Equal(items[3], view.Select(items[3]).Selection);
    }

    [Fact]
    public void AMissAndAPositionOutsideThePanelsClearTheSelection()
    {
        var view = View(Plots.Points([2, 8], [2, 8]).WithX(_ten).WithY(_ten));
        var layout = FixedTextLayout.Create(view.VisibleFigure);
        var selected = view.SelectAt(layout, At(layout, 2, 2));
        Assert.NotNull(selected.Selection);

        var center = At(layout, 2, 2);
        Assert.NotNull(selected.SelectAt(layout, new(center.X + 7.9, center.Y)).Selection);
        Assert.Null(selected.SelectAt(layout, new(center.X + 8.1, center.Y)).Selection);
        Assert.Null(selected.SelectAt(layout, At(layout, 5, 5)).Selection);
        foreach (var outside in new PointD[] { new(-1, 400), new(1200, 400), new(600, 800.5), new(1e300, -1e300) })
        {
            Assert.Empty(layout.FindItems(outside));
            Assert.Null(selected.SelectAt(layout, outside).Selection);
            Assert.Same(selected, selected.Zoom(layout, outside, 2));
            Assert.Same(selected, selected.Pan(layout, outside, center));
        }
    }

    [Fact]
    public void ALargeMarkerCountsUpToItsEdge()
    {
        var view = View(Panel.Create(Mark.Points([5], [5]).WithMarker(MarkerShape.Diamond).WithMarkerSize(16)).WithX(_ten).WithY(_ten));
        var layout = FixedTextLayout.Create(view.VisibleFigure);
        var center = At(layout, 5, 5);

        // A diamond with the area of a disc of radius 8 reaches 8 times the root of pi / 2, which is 10.03.
        var item = Assert.Single(layout.FindItems(new(center.X, center.Y + 10)));

        Assert.Empty(layout.FindItems(new(center.X, center.Y + 10.1)));
        var bounds = layout.GetBounds(item)!.Value;
        Assert.Equal(center.X, bounds.Center.X, 1e-9);
        Assert.Equal(center.Y, bounds.Center.Y, 1e-9);
        // The rectangle leaves room for the outline of 1.5 on each side.
        Assert.Equal(23.05, bounds.Width, 0.01);
    }

    [Theory]
    [InlineData(HistogramScale.Count)]
    [InlineData(HistogramScale.Density)]
    public void ABinIdentifiesEachOfItsRowsAndNoSingleRow(HistogramScale scale)
    {
        int[] readings = [0, 1, 1, 2, 4];
        var layer = Mark.Histogram(readings, Bins.Edges([0, 1, 4]), scale).WithKey("readings");
        var view = View(Panel.Create(layer).WithX(Axis.Linear().WithTitle("Reading")));
        var layout = FixedTextLayout.Create(view.VisibleFigure);
        var place = layout.Panels[0];
        var low = place.Y!.ToPosition(0.01);

        // The position is the upper edge of the last bin, which includes its edge.
        var byPointer = view.SelectAt(layout, new(place.X!.ToPosition(4), low)).Selection;
        var byKeys = view.Apply(ViewAction.SelectLast).Selection;

        Assert.NotNull(byPointer);
        Assert.Equal(byPointer, byKeys);
        Assert.Equal((null, 1), (byPointer.Row, byPointer.Bin));
        Assert.Equal([1, 2, 3, 4], byPointer.SourceRows);
        Assert.Equal(["lower", "upper", "count", "density"], byPointer.Names);
        Assert.Equal((1, 4, 4), (byPointer.Value<int>("lower"), byPointer.Value<int>("upper"), byPointer.Value<int>("count")));
        // Four of five readings in a bin of width 3.
        Assert.Equal(4.0 / 15, byPointer.Value<double>("density"));
        Assert.Equal(
            "panel-1, readings, bin 1 (counted from 0): Reading from 1 (included) to 4 (included), count = 4, density = 4/15, "
            + "rows 1, 2, 3, 4 (counted from 0).",
            byPointer.ToString());

        // The edge between the bins belongs to the second one, as the two readings of 1 do.
        Assert.Equal([1, 0], layout.FindItems(new(place.X.ToPosition(1), low)).Select(item => item.Bin!.Value));
        var first = view.Apply(ViewAction.SelectFirst).Selection!;
        Assert.Equal([0], first.SourceRows);
        Assert.Contains("from 0 (included) to 1 (excluded)", first.ToString(), StringComparison.Ordinal);
        Assert.Contains("row 0 (counted from 0).", first.ToString(), StringComparison.Ordinal);
        var bounds = layout.GetBounds(byPointer)!.Value;
        Assert.Equal(place.X.ToPosition(1), bounds.Left, 1e-9);
        Assert.Equal(place.X.ToPosition(4), bounds.Right, 1e-9);
        Assert.Equal(place.Y.ToPosition(0), bounds.Bottom, 1e-9);
    }

    [Fact]
    public void AnEmptyBinIsPassedOver()
    {
        var view = View(Panel.Create(Mark.Histogram<double>([0.5, 2.5], Bins.Edges<double>([0, 1, 2, 3]), HistogramScale.Count)));

        var first = view.Apply(ViewAction.SelectFirst);

        Assert.Equal(0, first.Selection!.Bin);
        var next = first.Apply(ViewAction.SelectNext);
        Assert.Equal(2, next.Selection!.Bin);
        // The ends stop the selection. It does not wrap.
        Assert.Same(next, next.Apply(ViewAction.SelectNext));
        Assert.Equal(first.Selection, next.Apply(ViewAction.SelectPrevious).Selection);
        Assert.Same(first, first.Apply(ViewAction.SelectPrevious));
    }

    [Fact]
    public void ALongListOfRowsIsShortenedOnlyInTheText()
    {
        var values = Enumerable.Repeat(0.1, 13).ToArray();
        var item = View(Panel.Create(Mark.Histogram(values, Bins.Edges<double>([0, 0.3]), HistogramScale.Count))).Apply(ViewAction.SelectFirst).Selection!;

        Assert.Equal(13, item.SourceRows.Length);
        Assert.Contains("rows 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 and 3 more", item.ToString(), StringComparison.Ordinal);
        // The density is 1 over the exact double nearest to 0.3, so the exact text has many digits.
        Assert.Equal("about 3.3333333333333335", item.ValueText("density"));
        Assert.Equal("0.3", item.ValueText("upper"));
    }

    [Fact]
    public void ASelectionStaysAfterAnotherSizeAndAReversedAxis()
    {
        foreach (var x in new[] { _ten, _ten.Reverse() })
        {
            var view = View(Plots.Points([1, 3, 9], [2, 7, 4]).WithX(x).WithY(_ten));
            var layout = FixedTextLayout.Create(view.VisibleFigure);
            view = view.SelectAt(layout, At(layout, 3, 7));
            Assert.Equal(1, view.Selection!.Row);

            var small = Layout(view.VisibleFigure, new(400, 300));
            Assert.NotEqual(At(layout, 3, 7), At(small, 3, 7));
            Assert.Equal(At(small, 3, 7).X, small.GetBounds(view.Selection)!.Value.Center.X, 1e-9);
            Assert.Equal(view.Selection, view.Select(null).SelectAt(small, At(small, 3, 7)).Selection);
        }
    }

    [Fact]
    public void PanningByKeyFollowsThePageOnAReversedAxis()
    {
        var points = Plots.Points([5], [5]);

        // A tenth of 10 units. The values to the right of a reversed axis are smaller.
        AssertLimits(View(points.WithX(_ten).WithY(_ten)).Apply(ViewAction.PanRight).Apply(ViewAction.PanUp), (1, 11), (1, 11));
        AssertLimits(View(points.WithX(_ten.Reverse()).WithY(_ten.Reverse())).Apply(ViewAction.PanRight).Apply(ViewAction.PanUp), (-1, 9), (-1, 9));
        AssertLimits(View(points.WithX(_ten).WithY(_ten)).Apply(ViewAction.PanLeft).Apply(ViewAction.PanDown), (-1, 9), (-1, 9));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADragMovesTheValueWithThePointer(bool reversed)
    {
        var axis = reversed ? _ten.Reverse() : _ten;
        var view = View(Plots.Points([5], [5]).WithX(axis).WithY(axis));
        var layout = FixedTextLayout.Create(view.VisibleFigure);

        var moved = view.Pan(layout, At(layout, 5, 5), At(layout, 7, 4));

        // The value 5 must go where 7 and 4 were.
        AssertLimits(moved, (-2, 8), (1, 11));
        var after = FixedTextLayout.Create(moved.VisibleFigure);
        // The labels are wider now, so compare the shares of the two plot areas.
        Assert.Equal(Share(layout, At(layout, 7, 4)), Share(after, At(after, 5, 5)), 1e-5);

        // A drag in two steps with the first layout ends in the same place, so an app can skip a drawing.
        var steps = view.Pan(layout, At(layout, 5, 5), At(layout, 6, 5)).Pan(layout, At(layout, 6, 5), At(layout, 7, 4));
        AssertLimits(steps, (-2, 8), (1, 11));

        static double Share(PlotLayout layout, PointD position) =>
            (position.X - layout.Panels[0].PlotArea.X) / layout.Panels[0].PlotArea.Width;
    }

    [Fact]
    public void ZoomingKeepsTheValueUnderThePointerAndKeysKeepTheMiddle()
    {
        var view = View(Plots.Points([5], [5]).WithX(_ten).WithY(_ten));
        var layout = FixedTextLayout.Create(view.VisibleFigure);

        // Half the length around 2 leaves 1 unit before it and 4 after. Around 8 it leaves 4 before it and 1 after.
        AssertLimits(view.Zoom(layout, At(layout, 2, 8), 2), (1, 6), (4, 9));
        AssertLimits(view.Zoom(layout, At(layout, 2, 8), 0.5), (-2, 18), (-8, 12));
        // 10 / 1.25 is 8.
        AssertLimits(view.Apply(ViewAction.ZoomIn), (1, 9), (1, 9));
        AssertLimits(view.Apply(ViewAction.ZoomOut), (-1.25, 11.25), (-1.25, 11.25));
        foreach (var factor in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("factor", () => view.Zoom(layout, At(layout, 2, 8), factor));
        }
    }

    [Fact]
    public void ALogarithmicAxisPansAndZoomsInPowersOfTen()
    {
        var log = Axis.Log10(new Range<int>(1, 10_000));
        var view = View(Plots.Points([1, 100, 1000], [2, 5, 3]).WithX(log).WithY(_ten));
        var layout = FixedTextLayout.Create(view.VisibleFigure);

        var zoomed = view.Zoom(layout, At(layout, 100, 5), 2);

        AssertLimits(zoomed, (10, 1000), (2.5, 7.5));
        // A tenth of two decades.
        AssertLimits(zoomed.Apply(ViewAction.PanRight), (15.8489, 1584.89), (2.5, 7.5));
        layout = FixedTextLayout.Create(zoomed.VisibleFigure);
        Assert.Equal(1, zoomed.SelectAt(layout, At(layout, 100, 5)).Selection!.Row);
        // The first point is now outside the limits, so neither the pointer nor the keys find it.
        Assert.Equal(1, zoomed.Apply(ViewAction.SelectFirst).Selection!.Row);
        Assert.Equal(2, zoomed.Apply(ViewAction.SelectLast).Selection!.Row);
    }

    [Fact]
    public void AUtcAxisSelectsPansAndZoomsInstants()
    {
        var start = new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);
        // The same instants with an offset. Selection keeps the caller's value, and the text is in UTC.
        DateTimeOffset[] times = [start, start.AddDays(4).ToOffset(TimeSpan.FromHours(2)), start.AddDays(8)];
        var view = View(Plots.Points(times, [1, 2, 3]).WithX(Axis.Utc(start, start.AddDays(8)).WithTitle("Date")).WithY(_ten));
        var layout = FixedTextLayout.Create(view.VisibleFigure);

        var middle = new PointD(layout.Panels[0].X!.ToPosition(times[1]), layout.Panels[0].Y!.ToPosition(2));
        var zoomed = view.Zoom(layout, middle, 4).SelectAt(layout, middle);

        var limits = zoomed.VisibleFigure.Panels[0].X.Domain!;
        Assert.Equal(start.AddDays(3).UtcTicks, (double)limits.Start.RoundToInteger(), 10.0);
        Assert.Equal(start.AddDays(5).UtcTicks, (double)limits.End.RoundToInteger(), 10.0);
        Assert.Equal(times[1], zoomed.Selection!.Value<DateTimeOffset>("x"));
        Assert.Equal(TimeSpan.FromHours(2), zoomed.Selection.Value<DateTimeOffset>("x").Offset);
        Assert.Equal("panel-1, layer-1, row 1 (counted from 0): Date = 2024-02-05T00:00:00.0000000Z, y = 2.", zoomed.Selection.ToString());
        Assert.Equal(zoomed.Selection, zoomed.Select(null).Apply(ViewAction.SelectNext).Selection);
        Assert.Same(zoomed.Figure, zoomed.Apply(ViewAction.Reset).VisibleFigure);
    }

    [Fact]
    public void TwoViewsOfAFigureAreIndependent()
    {
        var figure = Figure.Single(
            Panel.Create(Mark.Histogram<double>([0, 1, 1, 2, 4], Bins.Edges<double>([0, 1, 4]), HistogramScale.Count).WithKey("readings"), Mark.Points([1, 3], [1, 2])))
            .Prepare(Token);
        var (summary, svg, png) = (figure.Summary, Svg(figure), Png(figure));
        var table = figure.GetTable("readings");
        string[] values = [.. table.Names.SelectMany(name => table.ExactValues(name))];
        var first = ViewState.Create(figure);
        var second = ViewState.Create(figure).Apply(ViewAction.SelectLast);
        var (selected, shown) = (second.Selection, second.VisibleFigure);

        first = first.Apply(ViewAction.ZoomIn).Apply(ViewAction.PanRight).Apply(ViewAction.SelectNextLayer);

        Assert.NotEqual(summary, first.VisibleFigure.Summary);
        Assert.NotEqual(svg, Svg(first.VisibleFigure));
        Assert.Same(selected, second.Selection);
        Assert.Same(shown, second.VisibleFigure);
        Assert.NotEqual(first.Selection, second.Selection);
        Assert.Same(figure, second.VisibleFigure);
        Assert.Same(figure, first.Figure);
        // A view draws less but calculates nothing again.
        Assert.Same(table, first.VisibleFigure.GetTable("readings"));
        Assert.Equal(values, table.Names.SelectMany(name => table.ExactValues(name)));
        Assert.Equal(summary, figure.Summary);
        Assert.Equal(svg, Svg(figure));
        Assert.Equal(png, Png(figure));

        var reset = first.Apply(ViewAction.Reset);
        Assert.Same(figure, reset.VisibleFigure);
        Assert.Equal(first.Selection, reset.Selection);
        Assert.Same(reset, reset.Apply(ViewAction.Reset));
    }

    [Fact]
    public void AViewStartsFromTheRangeOfAnother()
    {
        var view = View(Plots.Points([5], [5]).WithX(_ten).WithY(_ten)).Apply(ViewAction.ZoomIn);

        var copy = ViewState.Create(view.VisibleFigure);

        AssertLimits(copy, (1, 9), (1, 9));
        Assert.Same(view.Figure, copy.Figure);
        AssertLimits(copy.Apply(ViewAction.Reset), (0, 10), (0, 10));
    }

    [Fact]
    public void AReplacedLayerKeepsTheSelectionOnlyWithTheSameValues()
    {
        var layer = Mark.Points([1, double.NaN, 3], [4, 5.0, 6]).WithKey("data");
        var figure = Figure.Single(Panel.Create(layer, Mark.Points([2], [2]).WithKey("other")).WithX(_ten).WithY(_ten));
        var view = ViewState.Create(figure.Prepare(Token)).Apply(ViewAction.SelectLast).Apply(ViewAction.ZoomOut);
        Assert.Equal(2, view.Selection!.Row);

        // Equal values in another array, with another style.
        var restyled = view.WithFigure(figure.ReplaceLayer("data", Mark.Points([1, double.NaN, 3], [4, 5.0, 6]).WithTitle("Data")).Prepare(Token));
        Assert.Equal(2, restyled.Selection!.Row);
        Assert.NotEqual(view.Selection, restyled.Selection);
        AssertLimits(restyled, (-1.25, 11.25), (-1.25, 11.25));
        Assert.Throws<ArgumentException>("item", () => restyled.Select(view.Selection));
        Assert.Throws<ArgumentException>("layout", () => restyled.SelectAt(FixedTextLayout.Create(view.VisibleFigure), new(1, 1)));

        // A change in another row, another order, a missing row, another kind of mark and a missing layer.
        Layer[] others =
        [
            Mark.Points([1.5, double.NaN, 3], [4, 5.0, 6]),
            Mark.Points([3, double.NaN, 1], [6, 5.0, 4]),
            Mark.Points([1, 2.0, 3], [4, 5.0, 6]),
            Mark.Line([1, double.NaN, 3], [4, 5.0, 6]),
        ];
        Assert.All(others, other => Assert.Null(view.WithFigure(figure.ReplaceLayer("data", other).Prepare(Token)).Selection));
        Assert.Null(view.WithFigure(Figure.Single(Panel.Create(layer.WithKey("new")).WithX(_ten).WithY(_ten)).Prepare(Token)).Selection);

        // A change of another layer leaves this one.
        var beside = view.WithFigure(figure.ReplaceLayer("other", Mark.Points([7], [7])).Prepare(Token));
        Assert.Equal(2, beside.Selection!.Row);
    }

    [Fact]
    public void AReplacedHistogramKeepsTheSelectionOnlyWithTheSameRowsInEachBin()
    {
        var bins = Bins.Edges<double>([0, 1, 4]);
        var figure = Figure.Single(Panel.Create(Mark.Histogram<double>([0, 1, 1, 2, 4], bins, HistogramScale.Density).WithKey("data")));
        var view = ViewState.Create(figure.Prepare(Token)).Apply(ViewAction.SelectLast);

        Assert.Equal(1, view.WithFigure(figure.ReplaceLayer("data", Mark.Histogram<double>([0, 1, 1, 2, 4], bins, HistogramScale.Density)).Prepare(Token)).Selection!.Bin);
        // The bins have the same counts, but the first has row 1 and not row 0.
        var swapped = figure.ReplaceLayer("data", Mark.Histogram<double>([1, 0, 1, 2, 4], bins, HistogramScale.Density));
        Assert.Null(view.WithFigure(swapped.Prepare(Token)).Selection);
    }

    [Fact]
    public void AnAxisWithOtherLimitsShowsAllOfThem()
    {
        var figure = Figure.Single(Plots.Points([1, 3], [4, 6]).WithX(_ten).WithY(_ten));
        var view = ViewState.Create(figure.Prepare(Token)).Apply(ViewAction.ZoomIn);

        var wider = Figure.Single(Plots.Points([1, 3], [4, 6]).WithX(Axis.Linear(new Range<int>(0, 20))).WithY(_ten)).Prepare(Token);

        AssertLimits(view.WithFigure(wider), (0, 20), (1, 9));
        Assert.Same(view, view.WithFigure(view.Figure));
    }

    [Fact]
    public void PanelsThatShareAnAxisMoveTogether()
    {
        var panel = Plots.Points([5], [5]).WithX(_ten).WithY(_ten);
        var figure = Figure.Grid(2, 2, panel, panel, panel, panel).WithSharedX(AxisSharing.Column).Prepare(Token);
        var view = ViewState.Create(figure).Apply(ViewAction.NextPanel);
        Assert.Equal("panel-2", view.Panel);

        view = view.Apply(ViewAction.ZoomIn);

        var panels = view.VisibleFigure.Panels;
        Assert.Equal([(0, 10), (1, 9), (0, 10), (1, 9)], panels.Select(each => Limits(each.X)));
        Assert.Equal([(0, 10), (1, 9), (0, 10), (0, 10)], panels.Select(each => Limits(each.Y)));
        Assert.Equal(4, FixedTextLayout.Create(view.VisibleFigure).Panels.Length);

        // The new figure shares across the grid, where the two columns had different ranges.
        var shared = view.WithFigure(Figure.Grid(2, 2, panel, panel, panel, panel).WithSharedX().Prepare(Token));
        Assert.All(shared.VisibleFigure.Panels, each => Assert.Equal((0, 10), Limits(each.X)));
        Assert.Equal((1, 9), Limits(shared.VisibleFigure.Panels[1].Y));
        Assert.Equal("panel-2", shared.Panel);
    }

    [Fact]
    public void AClickMovesTheKeysToItsPanel()
    {
        var figure = Figure.Grid(1, 2, Plots.Points([1, 2], [1, 2]).WithX(_ten).WithY(_ten), Plots.Points([6, 7], [6, 7]).WithX(_ten).WithY(_ten)).Prepare(Token);
        var view = ViewState.Create(figure);
        var layout = FixedTextLayout.Create(figure);

        view = view.SelectAt(layout, At(layout, 6, 6, panel: 1));

        Assert.Equal(("panel-2", "panel-2", 0), (view.Panel, view.Selection!.Panel, view.Selection.Row));
        Assert.Equal(1, view.Apply(ViewAction.SelectNext).Selection!.Row);
        // The selection of the other panel stays until the keys select something here.
        var previous = view.Apply(ViewAction.PreviousPanel);
        Assert.Equal(("panel-1", view.Selection), (previous.Panel, previous.Selection));
        Assert.Equal("panel-1", previous.Apply(ViewAction.SelectNext).Selection!.Panel);
        Assert.Same(previous, previous.Apply(ViewAction.PreviousPanel));
        Assert.Null(previous.Apply(ViewAction.ClearSelection).Selection);
    }

    [Fact]
    public void KeysMoveBetweenTheLayersThatHaveVisibleMarks()
    {
        var panel = Panel.Create(
            Mark.Line([1, 2], [1, 2]).WithKey("line"),
            Mark.Points([1, 2], [1, 2]).WithKey("first"),
            Mark.Points([3], [3]).WithKey("hidden").WithOpacity(0),
            Mark.Points([30], [3]).WithKey("outside"),
            Mark.Points([4, 5], [4, 5]).WithKey("last")).WithX(_ten).WithY(_ten);
        var view = View(panel);
        var layout = FixedTextLayout.Create(view.VisibleFigure);

        Assert.Empty(layout.FindItems(At(layout, 3, 3)));
        view = view.Apply(ViewAction.SelectLast);
        Assert.Equal(("first", 1), (view.Selection!.Layer, view.Selection.Row));
        view = view.Apply(ViewAction.SelectNextLayer);
        Assert.Equal(("last", 0), (view.Selection!.Layer, view.Selection.Row));
        Assert.Same(view, view.Apply(ViewAction.SelectNextLayer));
        Assert.Equal("first", view.Apply(ViewAction.SelectPreviousLayer).Selection!.Layer);
    }

    [Fact]
    public void AnItemOutsideTheVisibleRangeStaysSelectedWithoutBounds()
    {
        var view = View(Plots.Points([1, 5, 6], [1, 5, 6]).WithX(_ten).WithY(_ten)).Apply(ViewAction.SelectFirst);
        for (var i = 0; i < 3; i++)
        {
            view = view.Apply(ViewAction.ZoomIn);
        }

        Assert.Equal(0, view.Selection!.Row);
        Assert.Null(FixedTextLayout.Create(view.VisibleFigure).GetBounds(view.Selection));
        Assert.Equal(1, view.Apply(ViewAction.SelectNext).Selection!.Row);
    }

    [Fact]
    public void CategoriesStayWholeAndGiveTheirLabels()
    {
        var view = View(Plots.Points(["North", "South"], [2, 7]).WithX(Axis.Category().WithTitle("Site")).WithY(_ten));

        var zoomed = view.Apply(ViewAction.ZoomIn).Apply(ViewAction.PanRight);

        Assert.Equal(Limits(view.Figure.Panels[0].X), Limits(zoomed.VisibleFigure.Panels[0].X));
        Assert.Equal((1, 9), Limits(zoomed.VisibleFigure.Panels[0].Y));
        var item = zoomed.Apply(ViewAction.SelectLast).Selection!;
        Assert.Equal("panel-1, layer-1, row 1 (counted from 0): Site = South, y = 7.", item.ToString());
        Assert.Equal(1, item.Value<int>("x"));
    }

    [Fact]
    public void AnotherLabelInAnyRowClearsTheSelection()
    {
        // The places of the categories are 0 and 1 each time.
        static PreparedFigure Make(params string[] sites) =>
            Figure.Single(Plots.Points(sites, [2, 7]).WithX(Axis.Category()).WithY(_ten)).Prepare(Token);
        var view = ViewState.Create(Make("North", "South")).Apply(ViewAction.SelectFirst);

        Assert.Equal("North", view.WithFigure(Make("North", "South")).Selection?.ValueText("x"));
        Assert.Null(view.WithFigure(Make("East", "South")).Selection);
        Assert.Null(view.WithFigure(Make("North", "East")).Selection);
    }

    [Fact]
    public void AnEmptyFigureHasNothingToSelectOrMove()
    {
        var view = View(Plots.Points<double, double>([], []));
        var layout = Layout(view.VisibleFigure, new(400, 300));
        var center = layout.Panels[0].PlotArea.Center;

        Assert.All(Enum.GetValues<ViewAction>(), action => Assert.Same(view, view.Apply(action)));
        Assert.Same(view, view.SelectAt(layout, center));
        Assert.Same(view, view.Zoom(layout, center, 2));
        Assert.Throws<ArgumentOutOfRangeException>("action", () => view.Apply((ViewAction)99));
    }

    [Fact]
    public void AQuantilePlotGivesTheRowOfTheObservation()
    {
        var figure = Gallery.quantiles().Prepare(Token);
        var view = ViewState.Create(figure);
        var (_, layer) = figure.Panels[0].Layers.Select((layer, i) => (i, layer)).Single(pair => pair.layer.Kind == MarkKind.Points);

        while (view.Selection?.Layer != layer.Key)
        {
            view = view.Apply(ViewAction.SelectNextLayer);
        }

        // The first point is the smallest observation, wherever it was in the data.
        Assert.Equal(layer.Table!.SourceRows[0][0], view.Selection.Row);
        Assert.Equal(layer.Table.SourceRows[1][0], view.Apply(ViewAction.SelectNext).Selection!.Row);
    }

    [Fact]
    public void RangesStopBeforeTheArithmeticFails()
    {
        var start = new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);
        Axis[] axes =
        [
            _ten, _ten.Reverse(), Axis.Linear(new Range<double>(-1e300, 1e300)), Axis.Linear(new Range<double>(1e9, 1e9 + 1)),
            Axis.Log10(new Range<double>(1e-300, 1e300)), Axis.Log10(new Range<double>(1, 1.001)),
            Axis.SquareRoot(new Range<int>(0, 9)), Axis.SquareRoot(new Range<int>(4, 9)),
            Axis.Utc(start, start.AddDays(8)), Axis.Utc(DateTimeOffset.MinValue, DateTimeOffset.MaxValue), Axis.Utc(start, start.AddTicks(5)),
        ];
        foreach (var axis in axes)
        {
            var isUtc = axis.Kind == ScaleKind.Utc;
            var view = View((isUtc ? Plots.Line([start, start.AddDays(1)], [1, 2]) : Plots.Line([4, 5], [1, 2])).WithX(axis).WithY(_ten));
            foreach (var action in new[] { ViewAction.ZoomIn, ViewAction.PanLeft, ViewAction.ZoomOut, ViewAction.PanRight, ViewAction.PanLeft })
            {
                // An action stops changing the view once the range cannot go further.
                var steps = 0;
                for (var next = view.Apply(action); !ReferenceEquals(next, view); next = view.Apply(action))
                {
                    view = next;
                    var domain = view.VisibleFigure.Panels[0].X.Domain!;
                    Assert.True(domain.Start.CompareTo(domain.End) < 0);
                    if (++steps > 2_000)
                    {
                        // Panning a range of a millionth of the axis would take millions of steps.
                        break;
                    }
                }

                _ = view.VisibleFigure.Summary;
                Assert.NotNull(FigureLayout.Create(
                    view.VisibleFigure, new(1200, 800), new FixedTextMeasurer(), out _, TestContext.Current.CancellationToken));
            }

            Assert.Same(view.Figure, view.Apply(ViewAction.Reset).VisibleFigure);
        }
    }

    [Fact]
    public void ASquareRootAxisStopsAtZero()
    {
        var view = View(Plots.Points([4, 9], [1, 2]).WithX(Axis.SquareRoot(new Range<int>(4, 9))).WithY(_ten));

        // The roots are 2 to 3, so zero is two lengths before the start. Twenty steps of a tenth reach it.
        for (var i = 0; i < 25; i++)
        {
            view = view.Apply(ViewAction.PanLeft);
        }

        var domain = view.VisibleFigure.Panels[0].X.Domain!;
        Assert.True(domain.Start.IsZero);
        Assert.Equal(1, domain.End.ToDouble(), 1e-5);
    }

    [Fact]
    public void ChosenTicksComeBackIntoView()
    {
        var x = _ten.WithTicks([2, 11], ["low", "beyond"]);
        var view = View(Plots.Points([5], [5]).WithX(x).WithY(_ten));

        Assert.Equal(["low"], Labels(view));
        Assert.Equal(["low", "beyond"], Labels(view.Apply(ViewAction.PanRight)));
        // Neither tick is in 3 to 7, so the axis gets numbers.
        var layout = FixedTextLayout.Create(view.VisibleFigure);
        var zoomed = view.Zoom(layout, At(layout, 5, 5), 2.5);
        AssertLimits(zoomed, (3, 7), (3, 7));
        Assert.Contains("5.0", Labels(zoomed));
        Assert.DoesNotContain("low", Labels(zoomed));
        // A caller who wants no ticks gets none.
        Assert.Empty(Labels(View(Plots.Points([5], [5]).WithX(_ten.WithTicks<int>([])).WithY(_ten)).Apply(ViewAction.ZoomIn)));

        static string[] Labels(ViewState view) =>
            [.. FixedTextLayout.Create(view.VisibleFigure).Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text)];
    }

    [Fact]
    public void MinorTicksFollowTheVisibleRange()
    {
        // Only the first panel sets them, and both show them.
        var panel = Plots.Points([5], [5]).WithX(_ten).WithY(_ten);
        var figure = Figure.Grid(1, 2, panel.WithX(_ten.WithMinorTicks([0.5, 5.5, 10.5])), panel).WithSharedX().Prepare(Token);
        var view = ViewState.Create(figure);

        Assert.Equal([(0.5, 0.05), (5.5, 0.55)], Ticks(view, 0));
        // The range is 1 to 11, and then 2 to 10.
        view = view.Apply(ViewAction.PanRight);
        Assert.Equal([(5.5, 0.45), (10.5, 0.95)], Ticks(view, 0));
        view = view.Apply(ViewAction.ZoomIn);
        Assert.Equal([(5.5, 0.4375)], Ticks(view, 0));
        Assert.Equal(Ticks(view, 0), Ticks(view, 1));
        Assert.Equal([(0.5, 0.05), (5.5, 0.55)], Ticks(view.Apply(ViewAction.Reset), 1));

        static (double, double)[] Ticks(ViewState view, int panel) =>
            [.. view.VisibleFigure.Panels[panel].X.MinorTicks.Select(tick => (tick.Value.ToDouble(), Math.Round(tick.Fraction, 9)))];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ZoomingKeepsTheColorBar(bool shared)
    {
        var first = Panel.Create(Mark.Points([1, 5, 9], [1, 5, 9]).WithColorValues([-10, 0, 10]));
        var second = Panel.Create(Mark.Points([1, 5], [1, 5]).WithColorValues([0, 10]));
        var view = ViewState.Create(Figure.Grid(1, 2, first, second).WithSharedColorScale(shared).Prepare(Token));
        var whole = Labels(view);
        Assert.NotEmpty(whole);

        // The colors do not depend on the limits of the axes, so the bar stays as it was.
        view = view.Apply(ViewAction.ZoomIn).Apply(ViewAction.ZoomIn);
        Assert.NotEqual(view.Figure.Panels[0].X.Domain, view.VisibleFigure.Panels[0].X.Domain);
        Assert.Equal(whole, Labels(view));
        Assert.Equal(shared, view.VisibleFigure.Summary.Contains("Colors shared across the grid.", StringComparison.Ordinal));

        static string[] Labels(ViewState view) =>
            [.. FixedTextLayout.Create(view.VisibleFigure).Labels.Where(label => label.Role == LabelRole.ColorTick).Select(label => label.Text)];
    }

    [Fact]
    public void AColoredPointHasItsNumber()
    {
        // The position of row 1 is missing, so the rows of the caller and of the table differ. Row 3 has no color number.
        decimal?[] colors = [12.50m, 18m, 99m, null];
        var scale = ColorScale.LowToHigh(new Range<decimal>(10, 40)).WithTitle("Moisture (%)").WithMissingLabel("Not measured");
        var points = Mark.Points([1, double.NaN, 3, 4], [1, 2, 3.0, 4]).WithColorValues(Column.FromNullable(colors));
        var view = ViewState.Create(Figure.Single(Panel.Create(points).WithColorScale(scale)).Prepare(Token));

        var first = view.Apply(ViewAction.SelectFirst).Selection!;
        Assert.Equal(["x", "y", "color"], first.Names);
        Assert.Equal((12.50m, "12.5"), (first.Value<decimal>("color"), first.ValueText("color")));
        Assert.Equal("panel-1, layer-1, row 0 (counted from 0): x = 1, y = 1, Moisture (%) = 12.5.", first.ToString());
        Assert.Throws<ArgumentException>("name", () => first.Value<int>("color"));

        // A number above the limits has the color of 40, and only the text says what it is.
        var above = view.Apply(ViewAction.SelectFirst).Apply(ViewAction.SelectNext).Selection!;
        Assert.Equal((2, 99m), (above.Row, above.Value<decimal>("color")));

        // The table has a placeholder for a missing number. An item has no such value.
        var missing = view.Apply(ViewAction.SelectLast).Selection!;
        Assert.Equal(["x", "y"], missing.Names);
        Assert.Throws<ArgumentException>("name", () => missing.Value<decimal>("color"));
        Assert.Throws<ArgumentException>("name", () => missing.ValueText("color"));
        Assert.Equal("panel-1, layer-1, row 3 (counted from 0): x = 4, y = 4, Moisture (%) = Not measured.", missing.ToString());
    }

    [Theory]
    [InlineData("x")]
    [InlineData("y")]
    [InlineData("color")]
    public void ReadingAValueOfAColoredPointAllocatesNothing(string name)
    {
        var points = Mark.Points([1, 2], [3, 4]).WithColorValues([5, 6]);
        var item = ViewState.Create(Figure.Single(Panel.Create(points)).Prepare(Token)).Apply(ViewAction.SelectLast).Selection!;

        // The first call can compile code.
        var expected = item.Value<int>(name);
        var before = AllocationCounter.Start();
        var value = item.Value<int>(name);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal((expected, 0L), (value, allocated));
    }

    [Fact]
    public void AColorNumberIsNotReadAsACategoryOfAnAxis()
    {
        var points = Mark.Points([1, 2], ["North", "South"]).WithColorValues([1, 0]);
        var item = ViewState.Create(Figure.Single(Panel.Create(points).WithY(Axis.Category())).Prepare(Token)).Apply(ViewAction.SelectFirst).Selection!;

        Assert.Equal(("North", "1"), (item.ValueText("y"), item.ValueText("color")));
        Assert.EndsWith("x = 1, y = North, color = 1.", item.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AColoredPointUsesTheTitleAndLabelThatTheGridShares()
    {
        var scale = ColorScale.Around(0).WithTitle("Residual (mm)").WithMissingLabel("No reading");
        var first = Panel.Create(Mark.Points([1], [1]).WithColorValues([-10])).WithColorScale(scale);
        var second = Panel.Create(Mark.Points([1, 2], [1, 2]).WithColorValues(Column.FromNullable(new int?[] { 10, null })));
        var view = ViewState.Create(Figure.Grid(1, 2, first, second).WithSharedColorScale().Prepare(Token)).Apply(ViewAction.NextPanel);

        Assert.EndsWith("Residual (mm) = 10.", view.Apply(ViewAction.SelectFirst).Selection!.ToString(), StringComparison.Ordinal);
        Assert.EndsWith("Residual (mm) = No reading.", view.Apply(ViewAction.SelectLast).Selection!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherColorNumberClearsTheSelection()
    {
        var view = ViewState.Create(Prepare([12, 18, null], ColorScale.LowToHigh())).Apply(ViewAction.SelectFirst);

        // A scale is a style, but the numbers are data, also in a row that is not selected.
        Assert.Equal(0, view.WithFigure(Prepare([12, 18, null], ColorScale.Around(15))).Selection?.Row);
        Assert.Null(view.WithFigure(Prepare([12, 19, null], ColorScale.LowToHigh())).Selection);
        Assert.Null(view.WithFigure(Prepare([12, 18, 0], ColorScale.LowToHigh())).Selection);
        Assert.Null(view.WithFigure(Figure.Single(Plots.Points([1, 2, 3], [1, 2, 3])).Prepare(Token)).Selection);

        static PreparedFigure Prepare(int?[] colors, ColorScale scale) =>
            Figure.Single(Panel.Create(Mark.Points([1, 2, 3], [1, 2, 3]).WithColorValues(Column.FromNullable(colors))).WithColorScale(scale)).Prepare(Token);
    }

    [Fact]
    public void AFormatThatCannotNameAShortRangeIsReported()
    {
        var start = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var panel = Plots.Points([start, start.AddYears(8)], [1, 2]).WithX(Axis.Utc().WithTickFormat(TickFormat.Year));
        var view = ViewState.Create(Figure.Single(panel).Prepare(Token));

        // The axis is still several years long.
        view = view.Apply(ViewAction.ZoomIn).Apply(ViewAction.ZoomIn);
        var years = FixedTextLayout.Create(view.VisibleFigure).Labels.Where(label => label.Text.StartsWith("202", StringComparison.Ordinal));
        Assert.All(years, label => Assert.Equal(4, label.Text.Length));
        Assert.NotEmpty(years);

        // A few days hold no start of a year, and the caller can keep the view from before.
        for (var i = 0; i < 20; i++)
        {
            view = view.Apply(ViewAction.ZoomIn);
        }

        Assert.False(view.VisibleFigure.TryLayout(_page, Figure.DefaultTextStyle(), out _, out var diagnostics));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "x"), (Assert.Single(diagnostics).Code, diagnostics[0].Channel));
    }

    [Fact]
    public void EqualUnitsStayEqual()
    {
        var view = View(Plots.Points([0, 3], [0, 4]).WithX(_ten).WithY(Axis.Linear(new Range<int>(0, 5))).WithEqualUnits()).Apply(ViewAction.ZoomIn);

        var place = FixedTextLayout.Create(view.VisibleFigure).Panels[0];

        Assert.Equal(
            place.X!.ToPosition(3) - place.X.ToPosition(2), place.Y!.ToPosition(2) - place.Y.ToPosition(3), 1e-9);
    }

    [Fact]
    public void TheValuesNameTheirTypes()
    {
        var item = View(Plots.Points([0.1f], [0.10m]).WithX(_ten).WithY(_ten)).Apply(ViewAction.SelectFirst).Selection!;

        Assert.Equal(("0.1", "0.1"), (item.ValueText("x"), item.ValueText("y")));
        Assert.Equal(0.1f, item.Value<float>("x"));
        Assert.Equal(0.10m, item.Value<decimal>("y"));
        Assert.Throws<ArgumentException>("name", () => item.Value<double>("x"));
        Assert.Throws<ArgumentException>("name", () => item.ValueText("z"));
        Assert.Throws<ArgumentNullException>("name", () => item.ValueText(null!));
    }

    [Fact]
    public void CSharpAndFSharpSelectTheSame()
    {
        var panel = Panel.Create(
            Mark.Points([1, double.NaN, 3, 4], [5.5, 6, 7.25, 8]).WithKey("samples"),
            Mark.Histogram<double>([0, 1, 1, 2, 4], Bins.Edges<double>([0, 1, 4]), HistogramScale.Count).WithKey("readings"));
        var figure = Figure.Single(panel);
        var view = ViewState.Create(figure.Prepare(Token));
        var layout = Layout(view.VisibleFigure, _page);
        var steps = new List<ViewState>();

        view = view.SelectAt(layout, At(layout, 3, 7.25));
        steps.Add(view);
        view = view.Zoom(layout, At(layout, 3, 7.25), 2).Pan(layout, At(layout, 3, 7), At(layout, 2, 7));
        steps.Add(view);
        view = view.Apply(ViewAction.SelectNextLayer);
        steps.Add(view);
        view = view.Select(null).WithFigure(figure.WithTitle("Changed").Prepare(Token));
        steps.Add(view);

        var other = Gallery.viewSteps();
        Assert.Equal(steps.Select(step => step.Selection?.ToString()), other.Select(step => step.Selection?.ToString()));
        Assert.Equal(steps.Select(step => step.VisibleFigure.Summary), other.Select(step => step.VisibleFigure.Summary));
        Assert.Equal(steps.Select(step => Svg(step.VisibleFigure)), other.Select(step => Svg(step.VisibleFigure)));
        Assert.Equal(
            steps.Select(step => Layout(step.VisibleFigure, _page).Diagnostics.AsEnumerable()),
            other.Select(step => Layout(step.VisibleFigure, _page).Diagnostics.AsEnumerable()));
    }

    [Theory]
    [InlineData(nameof(ScaleKind.Linear), false)]
    [InlineData(nameof(ScaleKind.Linear), true)]
    [InlineData(nameof(ScaleKind.Log10), false)]
    [InlineData(nameof(ScaleKind.SquareRoot), false)]
    public void AnotherZoomKeepsThePointUnderThePointer(string kind, bool reversed)
    {
        // A third has no last digit, so the layout after the first zoom draws rounded limits.
        var x = kind switch
        {
            nameof(ScaleKind.Log10) => Axis.Log10(new Range<int>(1, 10)),
            nameof(ScaleKind.SquareRoot) => Axis.SquareRoot(new Range<int>(1, 9)),
            _ => Axis.Linear(new Range<int>(0, 1)),
        };
        var value = kind == nameof(ScaleKind.Linear) ? 0.35 : 3.1;
        var view = View(Plots.Points([value], [0.5]).WithX(reversed ? x.Reverse() : x).WithY(Axis.Linear(new Range<int>(0, 1))));
        var layout = FixedTextLayout.Create(view.VisibleFigure);
        view = view.Zoom(layout, layout.Panels[0].PlotArea.Center, 3);
        layout = FixedTextLayout.Create(view.VisibleFigure);
        var place = At(layout, value, 0.5);
        var share = (place.X - layout.Panels[0].PlotArea.Left) / layout.Panels[0].PlotArea.Width;

        var zoomed = view.Zoom(layout, place, 1e6);

        var after = FixedTextLayout.Create(zoomed.VisibleFigure);
        var item = zoomed.Apply(ViewAction.SelectFirst).Selection;
        Assert.NotNull(item);
        Assert.NotNull(after.GetBounds(item));
        // The labels differ, so compare the place within the plot area.
        var area = after.Panels[0].PlotArea;
        Assert.Equal(share, (At(after, value, 0.5).X - area.Left) / area.Width, 1e-4);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void APointOnACalculatedLimitStaysVisible(bool decimalAxis, bool decimalData)
    {
        // The double 0.1 is slightly more than a tenth, and 0.3 is slightly less than three tenths.
        var axis = decimalAxis ? Axis.Linear(new Range<decimal>(0m, 1m)) : Axis.Linear(new Range<double>(0, 1));
        int[] tenths = [.. Enumerable.Range(-10, 31)];
        var y = tenths.Select(_ => 5).ToArray();
        var panel = decimalData
            ? Plots.Points([.. tenths.Select(tenth => tenth / 10m)], y)
            : Plots.Points([.. tenths.Select(tenth => tenth / 10d)], y);
        var view = View(panel.WithX(axis).WithY(_ten));

        for (var step = 1; step <= 10; step++)
        {
            view = view.Apply(ViewAction.PanRight);
            AssertVisibleRows(view, 10 + step, 20 + step);
        }

        for (var step = 9; step >= -10; step--)
        {
            view = view.Apply(ViewAction.PanLeft);
            AssertVisibleRows(view, 10 + step, 20 + step);
        }
    }

    [Theory]
    [InlineData(typeof(int))]
    [InlineData(typeof(float))]
    [InlineData(typeof(double))]
    public void ASinglePrecisionPointOnACalculatedLimitStaysVisible(Type limits)
    {
        // The float 0.6 is about 0.60000002, and the float 0.7 is about 0.69999999.
        var axis = limits == typeof(int) ? Axis.Linear(new Range<int>(0, 1))
            : limits == typeof(float) ? Axis.Linear(new Range<float>(0, 1))
            : Axis.Linear(new Range<double>(0, 1));
        int[] tenths = [.. Enumerable.Range(-10, 31)];
        var view = View(Plots.Points([.. tenths.Select(tenth => tenth / 10f)], tenths.Select(_ => 5).ToArray()).WithX(axis).WithY(_ten));

        for (var step = 1; step <= 10; step++)
        {
            view = view.Apply(ViewAction.PanRight);
            AssertStep(view, step);
        }

        for (var step = 9; step >= -10; step--)
        {
            view = view.Apply(ViewAction.PanLeft);
            AssertStep(view, step);
        }

        static void AssertStep(ViewState view, int step)
        {
            AssertVisibleRows(view, 10 + step, 20 + step);
            // The text is as short as that of the values.
            Assert.StartsWith(
                string.Create(CultureInfo.InvariantCulture, $"X from {step / 10d} to {(step + 10) / 10d}. "), view.VisibleFigure.Summary, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ASinglePrecisionPointStaysVisibleAfterAZoom()
    {
        // The range becomes 0.48 to 0.68, 0.576 to 0.616 and 0.5988 to 0.6008. A step of a tenth is then 0.0002.
        var view = View(Plots.Points([0.6f], [5]).WithX(Axis.Linear(new Range<int>(0, 1))).WithY(_ten));
        foreach (var factor in new[] { 5, 5, 20 })
        {
            var layout = FixedTextLayout.Create(view.VisibleFigure);
            view = view.Zoom(layout, At(layout, 0.6, 5), factor);
        }

        for (var step = 0; step < 4; step++)
        {
            view = view.Apply(ViewAction.PanLeft);
        }

        Assert.StartsWith("X from 0.598 to 0.6. ", view.VisibleFigure.Summary, StringComparison.Ordinal);
        AssertVisibleRows(view, 0, 0);
    }

    [Fact]
    public void OnlySinglePrecisionDataMovesALimitOfASharedAxis()
    {
        var axis = Axis.Linear(new Range<double>(0, 1));
        var doubles = Plots.Points([0.6], [5]).WithX(axis).WithY(_ten);
        var singles = Plots.Points<NaFloat<float>, int>([NaFloat<float>.Na, 0.6f], [5, 5]).WithX(axis).WithY(_ten);
        var alone = View(doubles);
        var shared = ViewState.Create(Figure.Grid(1, 2, doubles, singles).WithSharedX().Prepare(Token));
        for (var step = 0; step < 4; step++)
        {
            (alone, shared) = (alone.Apply(ViewAction.PanLeft), shared.Apply(ViewAction.PanLeft));
        }

        Assert.Equal(0.6, alone.VisibleFigure.Panels[0].X.Domain!.End.ToDouble());
        // Both panels have the same limits, so that they stay aligned.
        Assert.Equal(shared.VisibleFigure.Panels[0].X.Domain, shared.VisibleFigure.Panels[1].X.Domain);
        Assert.Equal(1, shared.Apply(ViewAction.NextPanel).Apply(ViewAction.SelectFirst).Selection?.Row);
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(10, 1_234_567)]
    [InlineData(36_500, 0)]
    public void AnInstantOnACalculatedLimitStaysVisible(int days, int extraTicks)
    {
        var start = DateTimeOffset.UnixEpoch.AddTicks(extraTicks);
        var tenth = TimeSpan.FromDays(days / 10d);
        int[] tenths = [.. Enumerable.Range(-10, 31)];
        var view = View(Plots.Points([.. tenths.Select(i => start + (i * tenth))], tenths.Select(_ => 5).ToArray())
            .WithX(Axis.Utc(start, start.AddDays(days))).WithY(_ten));

        for (var step = 1; step <= 10; step++)
        {
            view = view.Apply(ViewAction.PanRight);
            AssertVisibleRows(view, 10 + step, 20 + step);
            var place = FixedTextLayout.Create(view.VisibleFigure).Panels[0];
            Assert.Equal(start + (step * tenth), place.X!.FromPositionUtc(place.PlotArea.Left));
        }

        for (var step = 9; step >= -10; step--)
        {
            view = view.Apply(ViewAction.PanLeft);
            AssertVisibleRows(view, 10 + step, 20 + step);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(7)]
    public void TheInstantThatALimitReportsIsVisible(int extraTicks)
    {
        // A tenth of the axis is a day and a part of a tick. The limits then report 0.3 as the tick before it and 0.7 as the one after.
        var start = DateTimeOffset.UnixEpoch;
        var end = start.AddDays(10).AddTicks(extraTicks);
        var shift = TimeSpan.FromDays(1) + TimeSpan.FromTicks(extraTicks < 5 ? 0 : 1);
        var view = View(Plots.Points([start + shift, end + shift], [5, 5]).WithX(Axis.Utc(start, end)).WithY(_ten)).Apply(ViewAction.PanRight);

        var place = FixedTextLayout.Create(view.VisibleFigure).Panels[0];

        Assert.Equal(start + shift, place.X!.FromPositionUtc(place.PlotArea.Left));
        Assert.Equal(end + shift, place.X.FromPositionUtc(place.PlotArea.Right));
        AssertVisibleRows(view, 0, 1);
    }

    [Fact]
    public void TheKeysPassOverABinThatIsTooNarrowToDraw()
    {
        // Both bins have a reading, but the first one has no width on any page.
        var view = View(Panel.Create(Mark.Histogram<double>([0, 0.5], Bins.Edges<double>([0, 1e-20, 1]), HistogramScale.Count)).WithX(_ten).WithY(_ten));
        var layout = Layout(view.VisibleFigure, _page);

        var first = view.Apply(ViewAction.SelectFirst);

        Assert.Equal(1, first.Selection!.Bin);
        Assert.NotNull(layout.GetBounds(first.Selection));
        Assert.Same(first, first.Apply(ViewAction.SelectPrevious));
        Assert.Equal([1], layout.FindItems(At(layout, 0, 0.5)).Select(item => item.Bin));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ABinThatOnlyTouchesALimitIsNotSelected(bool reversed, bool single)
    {
        decimal[] edges = [.. Enumerable.Range(-10, 31).Select(i => i / 10m)];
        decimal[] readings = [.. Enumerable.Range(-10, 30).Select(i => (i / 10m) + 0.05m)];
        var axis = Axis.Linear(new Range<decimal>(0m, 1m));
        var bins = single
            ? Mark.Histogram<float>([.. readings.Select(value => (float)value)], Bins.Edges<float>([.. edges.Select(edge => (float)edge)]), HistogramScale.Count)
            : Mark.Histogram(readings, Bins.Edges(edges), HistogramScale.Count);
        var view = View(Panel.Create(bins).WithX(reversed ? axis.Reverse() : axis).WithY(_ten));

        for (var step = 1; step <= 10; step++)
        {
            view = view.Apply(reversed ? ViewAction.PanLeft : ViewAction.PanRight);
            AssertBins(view, step);
        }

        for (var step = 9; step >= -10; step--)
        {
            view = view.Apply(reversed ? ViewAction.PanRight : ViewAction.PanLeft);
            AssertBins(view, step);
        }

        static void AssertBins(ViewState view, int step)
        {
            var layout = FixedTextLayout.Create(view.VisibleFigure);
            var (first, last) = (view.Apply(ViewAction.SelectFirst).Selection!, view.Apply(ViewAction.SelectLast).Selection!);
            Assert.Equal((10 + step, 19 + step), (first.Bin, last.Bin));
            Assert.NotNull(layout.GetBounds(first));
            Assert.NotNull(layout.GetBounds(last));
        }
    }

    [Fact]
    public void AnotherKeyWithTheSameLabelClearsTheSelection()
    {
        // The places of the categories are 0 and 1, and the labels are the same, each time.
        static PreparedFigure Make(int first)
        {
            var stages = Column.FromSeries(new Series<int>([first, 20])
                .WithCategories(CategorySet.CreateOrdered(first, 20))
                .WithValueLabels([new(first, "Started"), new(20, "Complete")]));
            return Figure.Single(Plots.Points(stages, Column.Copy([2, 7])).WithX(Axis.Category()).WithY(_ten)).Prepare(Token);
        }

        var view = ViewState.Create(Make(10)).Apply(ViewAction.SelectFirst);

        Assert.Equal("Started", view.WithFigure(Make(10)).Selection?.ValueText("x"));
        Assert.Null(view.WithFigure(Make(30)).Selection);
    }

    private static ViewState View(Panel panel) => ViewState.Create(Figure.Single(panel).Prepare(Token));

    private static PlotLayout Layout(PreparedFigure figure, SizeD size) =>
        figure.Layout(size, Figure.DefaultTextStyle(), CultureInfo.InvariantCulture);

    private static PointD At(PlotLayout layout, double x, double y, int panel = 0) =>
        new(layout.Panels[panel].X!.ToPosition(x), layout.Panels[panel].Y!.ToPosition(y));

    private static (double Start, double End) Limits(PreparedScale scale) => (scale.Domain!.Start.ToDouble(), scale.Domain.End.ToDouble());

    // A view rounds its limits to at least five digits of what is visible.
    private static void AssertLimits(ViewState view, (double Start, double End) x, (double Start, double End) y)
    {
        var panel = view.VisibleFigure.Panels[0];
        foreach (var (expected, actual) in new[] { (x, Limits(panel.X)), (y, Limits(panel.Y)) })
        {
            var tolerance = 1e-5 * (expected.End - expected.Start);
            Assert.Equal(expected.Start, actual.Start, tolerance);
            Assert.Equal(expected.End, actual.End, tolerance);
        }
    }

    // The keys and the layout must agree with the limits about which of the rows are visible.
    private static void AssertVisibleRows(ViewState view, int first, int last)
    {
        var layout = FixedTextLayout.Create(view.VisibleFigure);
        var rows = new List<int>();
        for (var next = view.Apply(ViewAction.ClearSelection).Apply(ViewAction.SelectFirst); next.Selection?.Row != rows.LastOrDefault(-1); next = next.Apply(ViewAction.SelectNext))
        {
            rows.Add(next.Selection!.Row!.Value);
            Assert.NotNull(layout.GetBounds(next.Selection));
        }

        Assert.Equal(Enumerable.Range(first, last - first + 1), rows);
    }

    private static string Svg(PreparedFigure figure)
    {
        using var stream = new MemoryStream();
        Layout(figure, _page).WriteSvg(stream);
        return Convert.ToBase64String(stream.ToArray());
    }

    private static string Png(PreparedFigure figure)
    {
        using var stream = new MemoryStream();
        Layout(figure, _page).WritePng(stream);
        return Convert.ToBase64String(stream.ToArray());
    }
}
