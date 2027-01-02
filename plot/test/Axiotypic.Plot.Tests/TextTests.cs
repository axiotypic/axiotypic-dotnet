// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class TextTests
{
    // Every character is 6 units wide, and a line is 10 units high.
    private static readonly FixedTextMeasurer _text = new();
    private static readonly SizeD _page = new(640, 480);
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(TextPlacement.Above, false)]
    [InlineData(TextPlacement.Above, true)]
    [InlineData(TextPlacement.Below, false)]
    [InlineData(TextPlacement.Below, true)]
    [InlineData(TextPlacement.Left, false)]
    [InlineData(TextPlacement.Right, true)]
    [InlineData(TextPlacement.Center, true)]
    public void ALabelStaysOnItsSideOfThePosition(TextPlacement placement, bool reversed)
    {
        foreach (var page in new[] { _page, new SizeD(480, 640) })
        {
            var axis = Axis.Linear(new Range<int>(0, 10));
            axis = reversed ? axis.Reverse() : axis;
            var panel = Panel.Create(Mark.Text([2], [5], ["North"]).WithTextPlacement(placement)).WithX(axis).WithY(axis);
            var layout = Layout(panel, page);
            var place = layout.Panels[0];
            var (x, y) = (place.X!.ToPosition(2), place.Y!.ToPosition(5));
            var label = Assert.Single(Texts(layout));

            // The text is 30 units wide.
            var (left, top) = placement switch
            {
                TextPlacement.Above => (x - 15, y - 6 - 10),
                TextPlacement.Below => (x - 15, y + 6),
                TextPlacement.Left => (x - 6 - 30, y - 5),
                TextPlacement.Right => (x + 6, y - 5),
                _ => (x - 15, y - 5),
            };
            Assert.Equal(left, label.Box.X, 1e-9);
            Assert.Equal(top, label.Box.Y, 1e-9);
            Assert.Equal((30.0, 10.0), (label.Box.Width, label.Box.Height));
            Assert.Equal(top + 8, label.Baseline.Y, 1e-9);
        }
    }

    [Fact]
    public void AboveBySixUnitsIsTheDefaultAndTheDistanceCanChange()
    {
        var layer = Mark.Text([2], [5], ["North"]);
        Assert.Equal(Box(layer), Box(layer.WithTextPlacement(TextPlacement.Above)));
        Assert.Equal(Box(layer).Y - 3.5, Box(layer.WithTextPlacement(TextPlacement.Above, 9.5)).Y, 1e-9);
        Assert.Equal(Box(layer.WithTextPlacement(TextPlacement.Center)), Box(layer.WithTextPlacement(TextPlacement.Center, 50)));

        static RectD Box(Layer layer) => Assert.Single(Texts(Layout(Panel.Create(layer)))).Box;
    }

    [Theory]
    [InlineData(TextConnector.Line)]
    [InlineData(TextConnector.Arrow)]
    public void AConnectorStartsAtTheNearestEdgeAndEndsAtTheProjectedPosition(TextConnector kind)
    {
        foreach (var page in new[] { _page, new SizeD(480, 640) })
            foreach (var reversed in new[] { false, true })
            {
                var axis = Axis.Linear(new Range<int>(0, 10));
                axis = reversed ? axis.Reverse() : axis;
                var text = Mark.Text([2], [5], ["North"]).WithTextPlacement(TextPlacement.Right, 14).WithTextConnector(kind);
                var layout = Layout(Panel.Create(text).WithX(axis).WithY(axis), page);
                var panel = layout.Panels[0];
                var position = new PointD(panel.X!.ToPosition(2), panel.Y!.ToPosition(5));
                var label = Assert.Single(Texts(layout));
                var connector = label.Connector;
                Assert.NotNull(connector);
                var line = connector!;

                Assert.Equal(Math.Clamp(position.X, label.Box.X, label.Box.Right), line.Start.X, 1e-9);
                Assert.Equal(Math.Clamp(position.Y, label.Box.Y, label.Box.Bottom), line.Start.Y, 1e-9);
                Assert.Equal(position.X, line.Tip.X, 1e-9);
                Assert.Equal(position.Y, line.Tip.Y, 1e-9);

                if (kind == TextConnector.Arrow)
                {
                    var head = FigureLayout.TextArrowHead(line)!.Value;
                    Assert.Equal(6, double.Hypot(head.Base.X - position.X, head.Base.Y - position.Y), 1e-9);
                    Assert.Equal(4, double.Hypot(head.Left.X - head.Right.X, head.Left.Y - head.Right.Y), 1e-9);
                }
                else
                {
                    Assert.Null(FigureLayout.TextArrowHead(line));
                }
            }
    }

    [Theory]
    [InlineData(TextPlacement.Center, 50, "covers")]
    [InlineData(TextPlacement.Above, 5, "too little room")]
    public void AConnectorIsOmittedButTheLabelAndItsSourceRowStay(TextPlacement placement, double distance, string reason)
    {
        var names = Mark.Text([1, 2], [1, 2], ["first", "second"])
            .WithTextPlacement(placement, distance).WithTextConnector(TextConnector.Arrow).WithKey("names");
        var layout = FigureLayout.Create(
            Figure.Single(Panel.Create(names)).Prepare(TestContext.Current.CancellationToken),
            _page, _text, out var problems, TestContext.Current.CancellationToken);

        Assert.NotNull(layout);
        Assert.Equal(["first", "second"], Texts(layout).Select(label => label.Text));
        Assert.All(Texts(layout), label => Assert.Null(label.Connector));
        Assert.Equal(2, problems.Length);
        Assert.All(problems, problem =>
        {
            Assert.Equal(
                (PlotDiagnosticCode.OmittedConnector, "panel-1", "names", "label"),
                (problem.Code, problem.Panel, problem.Layer, problem.Channel));
            Assert.Contains(reason, problem.Message, StringComparison.Ordinal);
        });
        Assert.Equal([0, 1], problems.Select(problem => problem.Row));
    }

    [Theory]
    [InlineData(TextConnector.Line)]
    [InlineData(TextConnector.Arrow)]
    public void APointOnTheLabelEdgeReportsAnOmittedConnector(TextConnector kind)
    {
        var names = Mark.Text([5], [5], ["middle"]).WithTextPlacement(TextPlacement.Left, 0).WithTextConnector(kind)
            .WithKey("names");
        var layout = FigureLayout.Create(
            Figure.Single(Panel.Create(names)).Prepare(TestContext.Current.CancellationToken),
            _page, _text, out var problems, TestContext.Current.CancellationToken);

        Assert.NotNull(layout);
        Assert.Null(Assert.Single(Texts(layout)).Connector);
        var problem = Assert.Single(problems);
        Assert.Equal((PlotDiagnosticCode.OmittedConnector, 0), (problem.Code, problem.Row));
        Assert.Contains("covers its position", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnArrowAsLongAsItsHeadSurvivesCoordinateRounding()
    {
        var axis = Axis.Linear(new Range<int>(0, 10));
        var names = Mark.Text([5], [4.451], ["middle"]).WithTextPlacement(TextPlacement.Below, 6)
            .WithTextConnector(TextConnector.Arrow).WithKey("names");
        var prepared = Figure.Single(Panel.Create(names).WithX(axis).WithY(axis)).Prepare(TestContext.Current.CancellationToken);

        foreach (var page in new[] { _page, new SizeD(480, 640) })
        {
            var layout = prepared.Layout(page, _style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
            Assert.DoesNotContain(layout.Diagnostics, diagnostic => diagnostic.Code == PlotDiagnosticCode.OmittedConnector);
            Assert.NotNull(Assert.Single(Texts(layout)).Connector);
        }
    }

    [Fact]
    public void AConnectorUsesTheLabelColorAndOpacityAndIsDrawnBeforeTheText()
    {
        var names = Mark.Text([1], [1], ["North"]).WithTextPlacement(TextPlacement.Right, 20)
            .WithTextConnector(TextConnector.Arrow).WithColor(new(200, 10, 20, 255)).WithOpacity(0.4);
        var page = XDocument.Parse(Svg(Panel.Create(names)));
        var connector = page.Descendants().Single(element => element.Attribute("stroke")?.Value == "#c80a14");
        var label = page.Descendants().Single(element => element.Name.LocalName == "title" && element.Value == "North");

        Assert.Equal("0.4", connector.Attribute("stroke-opacity")?.Value);
        Assert.True(connector.IsBefore(label));
        var head = page.Descendants().Single(element => element.Attribute("fill")?.Value == "#c80a14" && element.Name.LocalName == "path");
        Assert.Equal("0.4", head.Attribute("fill-opacity")?.Value);
    }

    [Fact]
    public void TurningConnectorsOffKeepsTheSvgByteForByte()
    {
        var text = Mark.Text([1, 2], [3, 4], ["a", "b"]);
        Assert.Equal(Svg(Panel.Create(text)), Svg(Panel.Create(text.WithTextConnector(TextConnector.None))));
    }

    [Fact]
    public void MissingPositionsAndLabelsAreOmittedBeforeTheLimitsAreChosen()
    {
        // Each omitted row has a coordinate that would change the limits.
        double[] x = [1, double.NaN, 1000, 1000, 1000, 3];
        double[] y = [1, 1000, double.NaN, 1000, 1000, 2];
        var figure = Figure.Single(Panel.Create(Mark.Text(x, y, ["a", "b", "c", null, "  ", "f"]).WithKey("names").WithTitle("Towns")));
        var prepared = figure.Prepare(Token);
        var table = prepared.GetTable("names");

        Assert.Equal([1, 2, 3, 4], table.OmittedRows);
        Assert.Equal([0, 5], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal(["x", "y", "label"], table.Names);
        Assert.Equal([1, 3], table.Values<double>("x"));
        Assert.Equal([1, 2], table.Values<double>("y"));
        Assert.Equal(["a", "f"], table.Values<string>("label"));
        Assert.Equal("X from 0.9 to 3.1. Y from 0.95 to 2.05. Towns (text), 2 labels, 4 omitted.", prepared.Summary);
        Assert.Equal(["a", "f"], Texts(Layout(figure.Panels[0])).Select(label => label.Text));

        // A flag in the column can say that a label is missing.
        var flagged = Mark.Text(Column.Copy([1, 2]), Column.Copy([1, 2]), Column.Copy(["a", "b"], [false, true]));
        Assert.Equal([0], Figure.Single(Panel.Create(flagged)).Prepare(Token).GetTable("layer-1").OmittedRows);
    }

    [Fact]
    public void OnlyThePositionsCountForTheLimits()
    {
        var points = Plots.Points([1, 2], [3, 5]);
        var named = points.Add(Mark.Text([1, 2], [3, 5], [new string('n', 40), "b"]));
        Assert.Equal(Figure.Single(points).Prepare(Token).Panels[0].X.Domain, Figure.Single(named).Prepare(Token).Panels[0].X.Domain);

        // A position of its own counts like that of a point.
        var far = Figure.Single(points.Add(Mark.Text([7], [3], ["far"]))).Prepare(Token).Panels[0].X.Domain;
        Assert.Equal(Figure.Single(Plots.Points([1, 7], [3, 5])).Prepare(Token).Panels[0].X.Domain, far);
    }

    [Fact]
    public void APositionOutsideFixedLimitsHasARowButNoLabel()
    {
        var panel = Panel.Create(Mark.Text([0, 5, 5, 10, 11], [5, 5, 12, 5, 5], ["start", "in", "high", "end", "out"]))
            .WithX(Axis.Linear(new Range<int>(0, 10))).WithY(Axis.Linear(new Range<int>(0, 10)));

        Assert.Equal(["start", "in", "end"], Texts(Layout(panel)).Select(label => label.Text));
        Assert.Equal(5, Figure.Single(panel).Prepare(Token).GetTable("layer-1").Values<string>("label").Length);
    }

    [Theory]
    [InlineData(TextPlacement.Left, 0, 5, "left")]
    [InlineData(TextPlacement.Right, 10, 5, "right")]
    [InlineData(TextPlacement.Above, 5, 10, "top")]
    [InlineData(TextPlacement.Below, 5, 0, "bottom")]
    public void ALabelThatLeavesThePageIsReportedWithItsRow(TextPlacement placement, int x, int y, string edge)
    {
        var panel = Panel.Create(Mark.Text([5, x], [5, y], ["in", "a long label"]).WithTextPlacement(placement, 60).WithKey("names"))
            .WithX(Axis.Linear(new Range<int>(0, 10))).WithY(Axis.Linear(new Range<int>(0, 10)));
        Assert.Null(FigureLayout.Create(Figure.Single(panel).Prepare(Token), _page, _text, out var faults, Token));

        var fault = Assert.Single(faults);
        Assert.Equal(
            (PlotDiagnosticCode.NotEnoughSpace, "panel-1", "names", "label", 1),
            (fault.Code, fault.Panel, fault.Layer, fault.Channel, fault.Row));
        Assert.Contains($"past the {edge} edge of the page of 640 by 480", fault.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryLabelThatCannotBeDrawnIsReported()
    {
        // One script is not supported, and two labels are too long. A second layer has a fault too.
        var axis = Axis.Linear(new Range<int>(0, 10));
        var first = Mark.Text([5, 5, 5, 5], [2, 4, 6, 8], ["漢", new string('w', 200), "ok", new string('n', 200)]).WithKey("first");
        var second = Mark.Text([10], [5], ["Brook"]).WithTextPlacement(TextPlacement.Right, 20).WithKey("second");
        var prepared = Figure.Single(Panel.Create(first, second).WithX(axis).WithY(axis)).Prepare(Token);

        Assert.False(prepared.TryLayout(_page, _style, out _, out var problems));
        Assert.Equal(
            [
                (PlotDiagnosticCode.UnsupportedLabel, "first", 0),
                (PlotDiagnosticCode.NotEnoughSpace, "first", 1),
                (PlotDiagnosticCode.NotEnoughSpace, "first", 3),
                (PlotDiagnosticCode.NotEnoughSpace, "second", 0),
            ],
            problems.Select(problem => (problem.Code, problem.Layer!, problem.Row!.Value)));
    }

    [Fact]
    public void LabelsThatAreNotDrawnCannotStopTheLayout()
    {
        var axis = Axis.Linear(new Range<int>(0, 10));
        var layer = Mark.Text([5, 10], [5, 5], ["漢", "Brook"]).WithTextPlacement(TextPlacement.Right, 20).WithKey("names");
        var plain = Plots.Points([1], [1]).WithX(axis).WithY(axis);
        var hidden = new[] { layer.WithOpacity(0), layer.WithOpacity(0.001), layer.WithColor(new(1, 2, 3, 0)) };
        Assert.All(hidden, text =>
        {
            var figure = Figure.Single(plain.Add(text)).Prepare(Token);
            Assert.True(figure.TryLayout(_page, _style, out var layout, out var problems));
            Assert.Empty(problems);
            Assert.Empty(Texts(layout));

            // The layer still has its table and its place in the summary.
            Assert.Equal(2, figure.GetTable("names").Values<string>("label").Length);
            Assert.Contains("names (text), 2 labels", figure.Summary, StringComparison.Ordinal);
        });
        Assert.False(Figure.Single(plain.Add(layer.WithOpacity(0.01))).Prepare(Token).TryLayout(_page, _style, out _, out _));

        // The position of a hidden label counts for the limits, like that of a hidden point.
        var far = Panel.Create(Mark.Text([1, 7], [1, 2], ["a", "b"]).WithOpacity(0));
        Assert.StartsWith("X from 0.7 to 7.3.", Figure.Single(far).Prepare(Token).Summary.Replace("7/10", "0.7", StringComparison.Ordinal)
            .Replace("73/10", "7.3", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void EachTextLayerDrawsItsOwnLabels()
    {
        var first = Mark.Text([1, 2], [1, 2], ["alpha", "beta"]).WithColor(new(200, 10, 20, 255));
        var second = Mark.Text([1, 2], [1, 2], ["gamma", "delta"]).WithTextPlacement(TextPlacement.Below);
        var panel = Panel.Create(first, second);
        Assert.Equal(["alpha", "beta", "gamma", "delta"], Texts(Layout(panel)).Select(label => label.Text));

        var page = XDocument.Parse(Svg(panel));
        Assert.Equal("#c80a14", Fill("alpha"));
        Assert.Equal("#c80a14", Fill("beta"));
        Assert.Equal("#000000", Fill("gamma"));
        Assert.Equal("#000000", Fill("delta"));

        string Fill(string text) => Assert.Single(
            Assert.Single(page.Descendants(), element => element.Name.LocalName == "title" && element.Value == text).Parent!.Descendants()
                .Select(element => element.Attribute("fill")?.Value).OfType<string>().Distinct());
    }

    [Fact]
    public void PositionsThatRoundTogetherAreReportedWithTheirRow()
    {
        var layer = Mark.Text([0L, 1L << 60, 5, (1L << 60) + 1], [1, 2, 3, 4], ["a", "b", null, "d"]).WithKey("names");
        var layout = FigureLayout.Create(Figure.Single(Panel.Create(layer)).Prepare(Token), _page, _text, out var problems, Token);
        Assert.NotNull(layout);
        var problem = Assert.Single(problems);
        Assert.Equal((PlotDiagnosticCode.PrecisionLoss, "names", "x"), (problem.Code, problem.Layer, problem.Channel));
        Assert.Contains(problem.Row, new int?[] { 1, 3 });
    }

    [Fact]
    public void ALabelCanEnterTheMarginUpToTheEdgeOfThePage()
    {
        // The position is 8 units from the right edge, and the label is 6 units wide.
        var panel = Panel.Create(Mark.Text([10], [5], ["a"]).WithTextPlacement(TextPlacement.Right, 2))
            .WithX(Axis.Linear(new Range<int>(0, 10)).WithTicks([5])).WithY(Axis.Linear(new Range<int>(0, 10)));
        var layout = Layout(panel);
        Assert.True(layout.Panels[0].PlotArea.Right < 634);
        Assert.Equal(640, Assert.Single(Texts(layout)).Box.Right, 1e-9);

        var farther = panel.ReplaceLayer("layer-1", panel.Layers[0].WithTextPlacement(TextPlacement.Right, 2.001));
        Assert.Null(FigureLayout.Create(Figure.Single(farther).Prepare(Token), _page, _text, out _, Token));
    }

    [Theory]
    [InlineData(TextPlacement.Right, "panel-1", "right")]
    [InlineData(TextPlacement.Left, "panel-2", "left")]
    public void ACellIsThePageOfItsPanel(TextPlacement placement, string panelKey, string edge)
    {
        // Both labels would fit on the page if they could enter the other cell.
        var axis = Axis.Linear(new Range<int>(0, 10)).Reverse();
        var plain = Plots.Points([5], [5]).WithX(axis).WithY(axis);
        var named = Panel.Create(Mark.Text([placement == TextPlacement.Right ? 0 : 10], [5], ["a long label here"]).WithTextPlacement(placement))
            .WithX(axis).WithY(axis);
        var figure = placement == TextPlacement.Right ? Figure.Grid(1, 2, named, plain) : Figure.Grid(1, 2, plain, named);
        foreach (var grid in new[] { figure, figure.WithSharedX().WithSharedY() })
        {
            Assert.Null(FigureLayout.Create(grid.Prepare(Token), _page, _text, out var faults, Token));
            var fault = Assert.Single(faults);
            Assert.Equal((panelKey, 0), (fault.Panel, fault.Row));
            Assert.Contains($"past the {edge} edge of the panel of 316 by 480", fault.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LabelsInAGridHavePagePositions()
    {
        var panel = Panel.Create(Mark.Text([1, 2, 3], [1, 2, 3], [null, "mid", null])).WithX(Axis.Linear().Reverse());
        var layout = FigureLayout.Create(Figure.Grid(2, 2, panel, panel, null, panel).Prepare(Token), _page, _text, out _, Token)!;
        Assert.Equal(3, Texts(layout).Count());
        Assert.All(layout.Panels.Zip(Texts(layout)), item =>
        {
            Assert.Equal(item.First.X!.ToPosition(2), item.Second.Box.X + 9, 1e-9);
            Assert.Equal(item.First.Y!.ToPosition(2) - 6, item.Second.Box.Bottom, 1e-9);
        });
    }

    [Fact]
    public void UnsupportedTextFollowsTheStyleAndNamesTheRow()
    {
        var figure = Figure.Single(Panel.Create(Mark.Text([1, 2, 3], [1, 2, 1], ["ok", "漢", null]).WithKey("names"))).Prepare(Token);
        Assert.False(figure.TryLayout(_page, _style, out _, out var problems));
        Check(Assert.Single(problems));

        var replace = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = UnsupportedText.Replace };
        var second = Figure.Single(Panel.Create(Mark.Text([1, 2, 3], [1, 2, 1], ["ok", "\uE000", null]).WithKey("names"))).Prepare(Token);
        Assert.True(second.TryLayout(_page, replace, out var layout, out problems));
        Check(Assert.Single(problems));
        Assert.Equal(["ok", "\uE000"], Texts(layout).Select(label => label.Text));

        static void Check(PlotDiagnostic problem)
        {
            Assert.Equal(
                (PlotDiagnosticCode.UnsupportedLabel, "names", "label", 1), (problem.Code, problem.Layer, problem.Channel, problem.Row));
            Assert.NotNull(problem.Label);
            Assert.NotNull(problem.Text);
        }
    }

    [Fact]
    public void ATallLetterMovesNoAxisAndLeavesLabelsOnOneBaseline()
    {
        var points = Plots.Points([1, 2, 3], [2, 2, 3]).WithX(Axis.Linear().WithTitle("x"));
        var named = points.Add(Mark.Text([1, 2], [2, 2], ["low", "Ẫ̂̂"]));
        var before = Figure.Single(points).Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token);
        var after = Figure.Single(named).Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token);

        Assert.Equal(before.Panels[0].PlotArea, after.Panels[0].PlotArea);
        Assert.Equal(before.Labels, after.Labels.Where(label => label.Role != LabelRole.Text));
        var texts = Texts(after).ToArray();
        Assert.Equal(texts[0].Baseline.Y, texts[1].Baseline.Y);
        Assert.True(texts[0].Box.Height > before.Labels[0].Box.Height);
    }

    [Fact]
    public void TextIsNoSeriesAndHasNoLegendEntry()
    {
        var names = Mark.Text([1, 2], [3, 5], ["a", "b"]).WithTitle("Sites").WithKey("names").WithColor(new(1, 2, 3, 255));
        var points = Mark.Points(Column.Copy([1, 2]), Column.Copy([3, 5])).WithTitle("Sites").WithKey("sites");
        var line = Mark.Line(Column.Copy([1, 2]), Column.Copy([3, 5])).WithTitle("Path").WithKey("path");
        var plain = Panel.Create(points, line);
        var named = Panel.Create(names, points, line);

        // The colors, styles and legends of the other layers stay the same, although the text comes first and shares a title.
        var prepared = Figure.Single(named).Prepare(Token).Panels[0].Layers;
        Assert.Equal([null, 0, 1], prepared.Select(layer => layer.Series));
        Assert.Equal([0, 0, 1], prepared.Select(layer => layer.Look));
        Assert.Equal(Legend(Layout(plain)), Legend(Layout(named)));
        var shared = Figure.Grid(1, 2, named, plain).WithSharedLegend();
        var layout = FigureLayout.Create(shared.Prepare(Token), _page, _text, out var problems, Token)!;
        Assert.Empty(problems);
        Assert.Equal(["Sites", "Path"], Legend(layout).Select(label => label.Text));

        // A layer with text alone has no legend at all.
        Assert.Empty(Legend(Layout(Panel.Create(names))));

        static IEnumerable<PlacedLabel> Legend(PlotLayout layout) => layout.Labels.Where(label => label.Role == LabelRole.Legend);
    }

    [Theory]
    [InlineData(PlotTheme.Light, "#000000")]
    [InlineData(PlotTheme.Dark, "#ffffff")]
    public void TheColorIsThatOfTheAxesUnlessTheCallerChoosesOne(PlotTheme theme, string ink)
    {
        var layer = Mark.Text([1, 2], [3, 5], ["a", "b"]);
        Assert.Equal((ink, null), Paint(layer));
        Assert.Equal((ink, null), Paint(layer.WithTitle("Towns")));
        Assert.Equal(("#c80a14", null), Paint(layer.WithColor(new(200, 10, 20, 255))));
        Assert.Equal((ink, "0.4"), Paint(layer.WithOpacity(0.4)));
        Assert.Empty(Find(layer.WithOpacity(0)));

        (string? Fill, string? Opacity) Paint(Layer text) => Assert.Single(Find(text).Distinct());

        (string? Fill, string? Opacity)[] Find(Layer text)
        {
            // The writer keeps the text of each label as the title of its outlines.
            var page = XDocument.Parse(Svg(Panel.Create(text), theme));
            return [.. page.Descendants().Where(element => element is { Name.LocalName: "title", Value: "a" or "b" })
                .SelectMany(title => title.Parent!.Descendants()).Where(element => element.Attribute("fill") is not null)
                .Select(element => (element.Attribute("fill")?.Value, element.Attribute("fill-opacity")?.Value))];
        }
    }

    [Fact]
    public void LayersPaintInOrder()
    {
        var text = Mark.Text([1, 2], [3, 5], ["a", "b"]).WithColor(new(200, 10, 20, 255));
        var bars = Mark.Rectangles([1], [2], [3], [5]).WithColor(new(10, 200, 20, 255));
        var (over, under) = (Svg(Panel.Create(bars, text)), Svg(Panel.Create(text, bars)));
        Assert.True(over.IndexOf("#0AC814", StringComparison.OrdinalIgnoreCase) < over.IndexOf("#C80A14", StringComparison.OrdinalIgnoreCase));
        Assert.True(under.IndexOf("#0AC814", StringComparison.OrdinalIgnoreCase) > under.IndexOf("#C80A14", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PositionsTakeTheTypesOfPoints()
    {
        DateTimeOffset[] dates = [new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2024, 1, 2, 3, 0, 0, TimeSpan.FromHours(3))];
        var utc = Panel.Create(Mark.Text(dates, [1.5m, 2.5m], ["first", "second"])).WithX(Axis.Utc());
        Assert.Equal(2, Texts(Layout(utc)).Count());
        Assert.Equal(dates, Figure.Single(utc).Prepare(Token).GetTable("layer-1").Values<DateTimeOffset>("x"));

        // A declared order puts B in the middle, although only B has a label.
        string[] towns = ["A", "B", "C"];
        var levels = Column.FromSeries(ReadOnlySeries.Create(towns).WithCategories(ReadOnlyCategorySet.Create(towns)));
        var labels = new string?[] { null, "Town B", null };
        var points = Mark.Points(levels, Column.Copy([1, 2, 3]));
        var panel = Panel.Create(points, Mark.Text(levels, Column.Copy([1, 2, 3]), Column.FromNullable(labels)).WithKey("names"));
        var layout = Layout(panel);
        var area = layout.Panels[0].PlotArea;
        var box = Assert.Single(Texts(layout)).Box;
        Assert.Equal(area.X + (area.Width / 2), box.X + (box.Width / 2), 1e-9);
        var table = Figure.Single(panel).Prepare(Token).GetTable("names");
        Assert.Equal((1, "B"), (Assert.Single(Assert.Single(table.SourceRows)), Assert.Single(table.Values<string>("x"))));

        // A page then shows a category by its name, even if the key is a number.
        Assert.Equal([true, false, false], table.Columns.Select(column => column.IsCategory));
        var upright = Panel.Create(Mark.Text([1, 2, 3], towns, ["a", "b", "c"])).WithY(Axis.Category());
        Assert.Equal([false, true, false], Figure.Single(upright).Prepare(Token).GetTable("layer-1").Columns.Select(column => column.IsCategory));

        // Without declared levels, the text has only one of the three categories.
        var loose = Plots.Points(towns, [1, 2, 3]).Add(Mark.Text(towns, [1, 2, 3], labels)).WithX(Axis.Category());
        Assert.False(Figure.Single(loose).TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(faults).Code);
    }

    [Fact]
    public void AnInfinitePositionIsReportedWithItsRow()
    {
        var layer = Mark.Text([1, double.PositiveInfinity, double.PositiveInfinity], [1.0, 2, 3], ["a", null, "c"]);
        Assert.False(Figure.Single(Panel.Create(layer)).TryPrepare(out _, out var faults));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "x", 2), (Assert.Single(faults).Code, faults[0].Channel, faults[0].Row));
    }

    [Fact]
    public void AnEmptyLayerHasATableAndNoLabels()
    {
        var figure = Figure.Single(Panel.Create(Mark.Text<int, int>([], [], []).WithTitle("Towns")));
        Assert.Equal("No usable rows. X has no limits. Y has no limits. Towns (text), 0 labels, 0 omitted.", figure.Prepare(Token).Summary);
        Assert.Empty(Texts(Layout(figure.Panels[0])));
        Assert.Empty(figure.Prepare(Token).GetTable("layer-1").Values<string>("label"));
    }

    [Fact]
    public void APageShowsTheLabelsInATable()
    {
        var layer = Mark.Text([1, 2], [3, 5], ["North", null]).WithTitle("Towns");
        var image = Assert.IsType<ImageBlock>(Assert.Single(Panel.Create(layer).ToContent(ContentOptions.Default).Blocks));
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new MarkdownContentWriter(output))
        {
            foreach (var block in image.Data.Blocks)
            {
                writer.WriteBlock(block);
            }
        }

        Assert.Contains("| North |", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Leaves out 1 observation with a missing value.", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void BadArgumentsAreRejectedByName()
    {
        Assert.Throws<ArgumentNullException>("x", () => Mark.Text<int, int>(null!, [1], ["a"]));
        Assert.Throws<ArgumentNullException>("y", () => Mark.Text<int, int>([1], null!, ["a"]));
        Assert.Throws<ArgumentNullException>("labels", () => Mark.Text([1], [1], null!));
        Assert.Throws<ArgumentException>("y", () => Mark.Text([1], [1, 2], ["a"]));
        Assert.Throws<ArgumentException>("labels", () => Mark.Text([1], [1], ["a", "b"]));

        var layer = Mark.Text([1], [1], ["a"]);
        Assert.Throws<ArgumentOutOfRangeException>("placement", () => layer.WithTextPlacement((TextPlacement)5));
        foreach (var distance in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>("distance", () => layer.WithTextPlacement(TextPlacement.Below, distance));
            Assert.Equal(distance, error.ActualValue);
        }

        Assert.Throws<InvalidOperationException>(() => Mark.Points(Column.Copy([1]), Column.Copy([1])).WithTextPlacement(TextPlacement.Below));
        Assert.Throws<InvalidOperationException>(() => Mark.Points(Column.Copy([1]), Column.Copy([1])).WithTextConnector(TextConnector.Line));
        Assert.Throws<ArgumentOutOfRangeException>("connector", () => layer.WithTextConnector((TextConnector)3));
        Assert.Throws<InvalidOperationException>(() => layer.WithLineWidth(2));
        Assert.Throws<InvalidOperationException>(() => layer.WithMarkerSize(2));
        Assert.Throws<InvalidOperationException>(() => layer.WithFillPattern(FillPattern.Dots));
    }

    [Fact]
    public void LayersCompareTheirTextAndItsPlace()
    {
        string?[] labels = ["a", null];
        var layer = Mark.Text([1, 2], [3, 4], labels);
        Assert.Equal(layer, Mark.Text([1, 2], [3, 4], ["a", null]));
        Assert.NotEqual(layer, Mark.Text([1, 2], [3, 4], ["a", "b"]));
        Assert.NotEqual(layer, layer.WithTextPlacement(TextPlacement.Below));
        Assert.NotEqual(layer.WithTextPlacement(TextPlacement.Below), layer.WithTextPlacement(TextPlacement.Below, 7));
        Assert.NotEqual(layer, layer.WithTextConnector(TextConnector.Line));
        Assert.NotEqual(layer.WithTextConnector(TextConnector.Line), layer.WithTextConnector(TextConnector.Arrow));

        // The layer has a copy.
        labels[0] = "changed";
        Assert.Equal(["a"], Figure.Single(Panel.Create(layer)).Prepare(Token).GetTable("layer-1").Values<string>("label"));
    }

    [Fact]
    public void BothLanguagesWriteTheSameLabels()
    {
        double[] x = [1, 2, 3];
        int[] y = [3, 5, 4];
        string?[] labels = ["North", null, "South"];
        var color = new Rgba32(200, 10, 20, 255);
        var csharp = Figure.Single(Panel.Create(
            Mark.Text(x, y, labels).WithTextPlacement(TextPlacement.Below, 8).WithTextConnector(TextConnector.Arrow)
                .WithColor(color).WithKey("names")));
        var layer = FSharp.Mark.withColor(color,
            FSharp.Mark.withTextConnector(TextConnector.Arrow,
                FSharp.Mark.withTextPlacement(TextPlacement.Below, 8, FSharp.Mark.text(x, y, labels))));
        var fsharp = FSharp.Figure.single(FSharp.Panel.single(FSharp.Mark.withKey("names", layer)));
        var columns = FSharp.Mark.textColumns(Column.Copy(x), Column.Copy(y), Column.FromNullable(labels));

        Assert.Equal(csharp, fsharp);
        Assert.Equal(Mark.Text(x, y, labels), columns);
        Assert.Equal(TableEmitter.Write(csharp.Prepare(Token)), TableEmitter.Write(fsharp.Prepare(Token)));
        Assert.Equal(csharp.Prepare(Token).Summary, fsharp.Prepare(Token).Summary);
        Assert.Equal(Svg(csharp.Panels[0]), Svg(fsharp.Panels[0]));
    }

    private static string Svg(Panel panel, PlotTheme theme = PlotTheme.Light)
    {
        using var stream = new MemoryStream();
        Figure.Single(panel).WithTheme(theme).Prepare().Layout(_page, _style, CultureInfo.InvariantCulture, Token).WriteSvg(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static PlotLayout Layout(Panel panel, SizeD? page = null)
    {
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(), page ?? _page, _text, out var faults, Token);
        Assert.Empty(faults.Select(fault => fault.Message));
        return layout!;
    }

    private static IEnumerable<PlacedLabel> Texts(PlotLayout layout) => layout.Labels.Where(label => label.Role == LabelRole.Text);
}
