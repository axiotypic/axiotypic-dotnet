// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks the labels on lines of equal value, and the gaps that they leave.</summary>
/// <remarks>
/// Every character is 6 units wide, and a line of text is 10 units high. The ends of a line that is 2 units wide stay 3 units from its
/// label.
/// </remarks>
public class ContourLabelTests
{
    private static readonly SizeD _page = new(640, 480);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AnOpenLineHasItsLabelInTheMiddle()
    {
        // One line goes up at x = 0.5, and the other goes across at y = 0.5.
        foreach (var up in (bool[])[true, false])
        {
            var layout = Layout(Mark.Contours((x, y) => up ? x : y, new(0, 1), new(0, 1), 2, 2, [0.5]));
            var (x, y) = (layout.Panels[0].X!, layout.Panels[0].Y!);
            var middle = new PointD(x.ToPosition(0.5), y.ToPosition(0.5));
            var label = Assert.Single(Levels(layout));
            Assert.Equal("0.5", label.Text);
            Assert.Equal((18.0, 10.0), (label.Box.Width, label.Box.Height));
            FixedTextLayout.CheckPoint(middle, Center(label));
            Assert.Equal(label.Box.Y + 8, label.Baseline.Y, 1e-9);

            var pieces = SvgFile.Read(layout.Picture).Lines;
            Assert.Equal(2, pieces.Length);
            foreach (var end in (PointD[])[pieces[0][^1], pieces[1][0]])
            {
                Assert.Equal(up ? 0 : 12, Math.Abs(end.X - middle.X), 0.001);
                Assert.Equal(up ? 8 : 0, Math.Abs(end.Y - middle.Y), 0.001);
            }
        }
    }

    [Fact]
    public void AWiderLineLeavesAWiderGap()
    {
        var layout = Layout(Mark.Contours((x, _) => x, new(0, 1), new(0, 1), 2, 2, [0.5]).WithLineWidth(8));
        var pieces = SvgFile.Read(layout.Picture).Lines;
        Assert.Equal(10 + (2 * (2 + 4)), Math.Abs(pieces[0][^1].Y - pieces[1][0].Y), 0.002);
    }

    [Theory]
    [InlineData(2)] // No crossing on the grid.
    [InlineData(0.9)] // A line outside the plot area.
    public void AnUndrawnContourDoesNotWidenAnotherLinesGap(double level)
    {
        var visible = Mark.Contours((x, _) => x, new(0, 1), new(0, 1), 2, 2, [0.5]);
        var hidden = Mark.Contours((x, _) => x, new(0, 1), new(0, 1), 2, 2, [level]).WithLineWidth(8);
        var panel = Panel.Create(visible, hidden).WithX(Axis.Linear(new Range<double>(0, 0.75)));
        var layout = Layout(panel);
        Assert.Equal("0.5", Assert.Single(Levels(layout)).Text);
        var pieces = SvgFile.Read(layout.Picture).Lines;
        Assert.Equal(2, pieces.Length);
        // The gap spans a 10-unit label with 2 units of space and a 1-unit cap at each end.
        Assert.Equal(16, Math.Abs(pieces[0][^1].Y - pieces[1][0].Y), 0.002);
    }

    [Fact]
    public void AClosedLineHasItsLabelAtTheTopAndStaysInOnePiece()
    {
        // The value is the distance from the origin, so the line of 1 is nearly a circle.
        var layer = Mark.Contours((x, y) => Math.Sqrt((x * x) + (y * y)), new(-2, 2), new(-2, 2), 41, 41, [1]);
        foreach (var reversed in (bool[])[false, true])
        {
            var axis = reversed ? Axis.Linear().Reverse() : Axis.Linear();
            var layout = Layout(Panel.Create(layer).WithX(axis).WithY(axis));
            var place = layout.Panels[0];
            var label = Assert.Single(Levels(layout));
            FixedTextLayout.CheckPoint(new(place.X!.ToPosition(0), place.Y!.ToPosition(reversed ? -1 : 1)), Center(label));

            // The line starts on one side of the label and goes around to the other side.
            var line = Assert.Single(SvgFile.Read(layout.Picture).Lines);
            Assert.Equal(12, Math.Abs(line[0].X - line[^1].X), 0.002);
            Assert.Equal(place.X.ToPosition(0), (line[0].X + line[^1].X) / 2, 0.01);
        }
    }

    [Fact]
    public void EachLabelIsAtAPointWithItsLevel()
    {
        var layer = Mark.Contours(Peaks, new(-3, 3), new(-3, 3), 201, 201);
        foreach (var page in (SizeD[])[_page, new(480, 640), new(1200, 800)])
        {
            var layout = Layout(Panel.Create(layer), page, out _);
            var place = layout.Panels[0];
            var labels = Levels(layout).ToArray();
            Assert.True(labels.Length >= 8, $"Only {labels.Length} labels.");
            Assert.All(labels, label =>
            {
                var center = Center(label);
                var (x, y) = (Invert(place.X!, center.X), Invert(place.Y!, center.Y));
                Assert.Equal(double.Parse(label.Text, CultureInfo.InvariantCulture), Peaks(x, y), 0.01);
            });
        }

        static double Invert(PlotScale scale, double position)
        {
            var (start, end) = (scale.ToPosition(0), scale.ToPosition(1));
            return (position - start) / (end - start);
        }
    }

    [Theory]
    [InlineData(640, 480, 2)]
    [InlineData(300, 200, 2)]
    [InlineData(1200, 800, 8)]
    public void NoLineGoesThroughALabelAndNoLabelsOverlap(int width, int height, int lineWidth)
    {
        // The second layer crosses the lines of the first one.
        var peaks = Mark.Contours(Peaks, new(-3, 3), new(-3, 3), 61, 61).WithLineWidth(lineWidth);
        var planes = Mark.Contours((x, y) => x + (2 * y), new(-3, 3), new(-3, 3), 3, 3).WithLineWidth(lineWidth);
        var layout = Layout(Panel.Create(peaks, planes), new(width, height), out var problems);
        Assert.All(problems, problem => Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, problem.Code));
        var boxes = Levels(layout).Select(label => label.Box).ToArray();
        Assert.True(boxes.Length >= 5, $"Only {boxes.Length} labels.");

        var area = layout.Panels[0].PlotArea;
        var lines = SvgFile.Read(layout.Picture).Lines;
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            Assert.True(box.X >= area.X && box.Right <= area.Right && box.Y >= area.Y && box.Bottom <= area.Bottom);
            Assert.DoesNotContain(boxes[..i], other =>
                other.X < box.Right && box.X < other.Right && other.Y < box.Bottom && box.Y < other.Bottom);

            // The file has three decimals, and the ink reaches half the width of a line beyond it.
            var reach = (lineWidth / 2.0) + 1.99;
            var around = new RectD(box.X - reach, box.Y - reach, box.Width + (2 * reach), box.Height + (2 * reach));
            Assert.All(lines, line => Assert.All(
                line.Zip(line.Skip(1)), segment => Assert.False(LabeledLine.Meets(segment.First, segment.Second, around))));
        }
    }

    [Theory]
    // The gap is 16 units, which is a third of 48.
    [InlineData(48.01, true)]
    [InlineData(47.99, false)]
    public void ALineShorterThanThreeGapsIsWholeAndReported(double length, bool isLabeled)
    {
        var layer = Mark.Contours((x, _) => x, new(0, 1), new(0, 1), 2, 2, [0.5]).WithKey("flat");
        var panel = Panel.Create(layer).WithX(Axis.Linear(new Range<double>(0, 1)));

        // The labels of the ticks change the height a little, so measure it with nearly the same limits.
        var height = Show(450 / length, out _).Panels[0].PlotArea.Height;
        var layout = Show(height / length, out var problems);
        Assert.Equal(length, layout.Panels[0].Y!.ToPosition(0) - layout.Panels[0].Y!.ToPosition(1), 0.001);

        Assert.Equal(isLabeled ? 2 : 1, SvgFile.Read(layout.Picture).Lines.Length);
        Assert.Equal(isLabeled ? 1 : 0, Levels(layout).Count());
        if (isLabeled)
        {
            Assert.Empty(problems);
        }
        else
        {
            var problem = Assert.Single(problems);
            Assert.Equal(
                (PlotDiagnosticCode.NotEnoughSpace, "panel-1", "flat", "label", null),
                (problem.Code, problem.Panel, problem.Layer, problem.Channel, problem.Row));
            Assert.Contains("No room to label 1 line of layer 'flat', at level 0.5.", problem.Message, StringComparison.Ordinal);
            Assert.Equal(layout.Diagnostics, problems);
        }

        PlotLayout Show(double width, out ImmutableArray<PlotDiagnostic> found) =>
            Layout(panel.WithY(Axis.Linear(new Range<double>(0.5 - (width / 2), 0.5 + (width / 2)))), _page, out found);
    }

    [Fact]
    public void AllLinesWithoutRoomAreInOneWarning()
    {
        // Each of these lines is too close to the next one. The line of 0.9 has room.
        var layer = Mark.Contours((x, _) => x, new(0, 1), new(0, 1), 2, 2, [0.5, 0.505, 0.51, 0.9]);
        var layout = Layout(Panel.Create(layer), _page, out var problems);
        Assert.Equal(["0.9"], Levels(layout).Select(label => label.Text));
        Assert.Contains("3 lines of layer 'layer-1', at levels 0.5, 0.505, 0.51.", Assert.Single(problems).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALabelMovesAlongItsLineAwayFromAnotherLayer()
    {
        // A line at x = 0.5 goes through the middle of the first line, which goes across at y = 0.5.
        var across = Mark.Contours((_, y) => y, new(0, 1), new(0, 1), 2, 2, [0.5]);
        var up = Mark.Contours((x, _) => x, new(0, 1), new(0, 1), 2, 2, [0.5]);
        var layout = Layout(Panel.Create(across, up));
        var place = layout.Panels[0];
        var middle = new PointD(place.X!.ToPosition(0.5), place.Y!.ToPosition(0.5));
        var centers = Levels(layout).Select(Center).ToArray();

        // A label moves by 4 units at a time. The first one has to be more than 9 + 3 units from the other line. The second one has to be
        // more than 5 + 3 + 5 units from the middle of the first, which is beside it.
        Assert.Equal(2, centers.Length);
        Assert.Equal((16.0, 0.0), (Math.Round(Math.Abs(centers[0].X - middle.X), 6), Math.Round(Math.Abs(centers[0].Y - middle.Y), 6)));
        Assert.Equal((0.0, 16.0), (Math.Round(Math.Abs(centers[1].X - middle.X), 6), Math.Round(Math.Abs(centers[1].Y - middle.Y), 6)));
    }

    [Fact]
    public void ALabelStaysOffTheTextOfTheCaller()
    {
        var line = Mark.Contours((_, y) => y, new(0, 1), new(0, 1), 2, 2, [0.5]);
        var text = Mark.Text([0.5], [0.5], ["Here"]).WithTextPlacement(TextPlacement.Center);
        foreach (var panel in (Panel[])[Panel.Create(line, text), Panel.Create(text, line)])
        {
            var layout = Layout(panel);
            var level = Assert.Single(Levels(layout)).Box;
            var here = Assert.Single(layout.Labels, label => label.Role == LabelRole.Text).Box;
            Assert.True(level.Right + 3 <= here.X || here.Right + 3 <= level.X);
        }
    }

    [Theory]
    [InlineData(-0.5, 2, -2, 2)]
    [InlineData(-2, 0.5, -2, 2)]
    [InlineData(-2, 2, -0.5, 2)]
    [InlineData(-2, 2, -2, 0.5)]
    public void ALineCutAtOneSideHasOneLabel(double left, double right, double bottom, double top)
    {
        // The line starts somewhere on the circle. That point is an end only if it is where the limit cuts the line.
        var layer = Mark.Contours((x, y) => Math.Sqrt((x * x) + (y * y)), new(-2, 2), new(-2, 2), 41, 41, [1]);
        var layout = Layout(Panel.Create(layer)
            .WithX(Axis.Linear(new Range<double>(left, right))).WithY(Axis.Linear(new Range<double>(bottom, top))));
        Assert.Single(Levels(layout));
        Assert.Equal(2, SvgFile.Read(layout.Picture).Lines.Length);
    }

    [Fact]
    public void EachPartInsideTheLimitsHasALabel()
    {
        // The limits keep an arc of the circle on each side.
        var layer = Mark.Contours((x, y) => Math.Sqrt((x * x) + (y * y)), new(-2, 2), new(-2, 2), 41, 41, [1]);
        var layout = Layout(Panel.Create(layer).WithY(Axis.Linear(new Range<double>(-0.5, 0.5))));
        Assert.Equal(["1", "1"], Levels(layout).Select(label => label.Text));
        Assert.Equal(4, SvgFile.Read(layout.Picture).Lines.Length);

        // Outside the limits there is nothing to label or to report.
        Assert.Empty(Levels(Layout(Panel.Create(layer).WithY(Axis.Linear(new Range<double>(1.5, 2))))));
    }

    [Fact]
    public void ALineThatOnlyTouchesTheLimitsIsNotReported()
    {
        // x + y = 1 meets the corner of the plot area at (0.5, 0.5).
        var axis = Axis.Linear(new Range<double>(0.5, 1));
        var layout = Layout(Panel.Create(Mark.Contours((x, y) => x + y, new(0, 1), new(0, 1), 2, 2, [1])).WithX(axis).WithY(axis));
        Assert.Empty(Levels(layout));
        Assert.Single(SvgFile.Read(layout.Picture).Lines);
    }

    [Theory]
    [InlineData(0)]
    // The line starts beside the label, which hides its first point.
    [InlineData(3)]
    [InlineData(-3)]
    [InlineData(100)]
    [InlineData(-100)]
    public void TheStartOfAClosedLineMakesNoDifference(double start)
    {
        // A diamond from (100, 20) at the top to (100, 180). The start is on its right edges, or on its left ones if negative.
        PointD[] corners = [new(100, 20), new(180, 100), new(100, 180), new(20, 100)];
        var edge = (int)(Math.Abs(start) / 80);
        var side = Math.Sign(start);
        var first = edge == 0 ? new PointD(100 + start, 20 + Math.Abs(start)) : new PointD(100 + (side * (160 - Math.Abs(start))), 20 + Math.Abs(start));
        var next = start >= 0 ? edge + 1 : 4 - edge;
        PointD[] points = [first, .. Enumerable.Range(next, 4).Select(i => corners[i % 4]), first];
        foreach (var blocked in (bool[])[false, true])
        {
            var line = new LabeledLine(points, isClosed: true);
            var room = new LabelRoom(new(0, 0, 200, 200));
            room.Add(line);
            if (blocked)
            {
                // The label then goes down the right side until it is clear of this one.
                room.Add(new RectD(90, 10, 20, 20));
            }

            var found = room.TryTake(line, new(10, 6), 1, Token);
            Assert.NotNull(found);
            var (box, hidden) = found.Value;
            // Five steps of four units along the edge move it down by 14.1. It needs 14.
            var moved = blocked ? 5 * 4 / Math.Sqrt(2) : 0;
            FixedTextLayout.CheckPoint(new(95 + moved, 17 + moved), new(box.X, box.Y));

            var path = new PathBuilder();
            line.AddTo(path, hidden);
            var drawn = path.Build();
            Assert.Equal(1, drawn.Commands.ToArray().Count(command => command == PathCommand.Move));

            // The margin is one unit, so the ends are four units above and below the middle, or on both sides of the top.
            PointD[] ends = [drawn.Points[0], drawn.Points[^1]];
            PointD[] expected = blocked
                ? [new(100 + moved - 4, 20 + moved - 4), new(100 + moved + 4, 20 + moved + 4)]
                : [new(96, 24), new(104, 24)];
            foreach (var (end, place) in ends.OrderBy(point => point.X).Zip(expected))
            {
                FixedTextLayout.CheckPoint(place, end);
            }

            var length = drawn.Points.ToArray().Zip(drawn.Points[1..].ToArray(), (a, b) => double.Hypot(a.X - b.X, a.Y - b.Y)).Sum();
            Assert.Equal((320 - 8) * Math.Sqrt(2), length, 1e-6);
        }
    }

    [Theory]
    [InlineData(31, true)]
    // The only free places are too close to the end of the line.
    [InlineData(27, false)]
    public void AnOpenLineShowsOnBothSidesOfItsLabel(double free, bool isLabeled)
    {
        var line = new LabeledLine([new(0, 50), new(200, 50)], isClosed: false);
        var room = new LabelRoom(new(0, 0, 200, 100));
        room.Add(line);
        room.Add(new RectD(free, 40, 200 - free, 20));

        // The label is 20 units wide, so at least 10 units of the line must be left before it.
        var found = room.TryTake(line, new(20, 10), 0, Token);
        Assert.Equal(isLabeled ? new RectD(10, 45, 20, 10) : null, found?.Box);
    }

    [Theory]
    [InlineData(0, 4, 200, 4)]
    [InlineData(0, 196, 200, 196)]
    [InlineData(4, 0, 4, 200)]
    [InlineData(196, 0, 196, 200)]
    public void ALabelStaysInsideThePlotArea(double left, double top, double right, double bottom)
    {
        var line = new LabeledLine([new(left, top), new(right, bottom)], isClosed: false);
        var room = new LabelRoom(new(0, 0, 200, 200));
        room.Add(line);
        Assert.Null(room.TryTake(line, new(10, 10), 1, Token));
        Assert.NotNull(room.TryTake(line, new(8, 8), 1, Token));
    }

    [Fact]
    public void AHiddenLayerHasNoLabelsAndTakesNoRoom()
    {
        var line = Mark.Contours((_, y) => y, new(0, 1), new(0, 1), 2, 2, [0.5]);
        var hidden = Mark.Contours((x, _) => x, new(0, 1), new(0, 1), 2, 2, [0.5]).WithOpacity(0);
        Assert.Equal(Levels(Layout(line)), Levels(Layout(Panel.Create(hidden, line))));
    }

    [Theory]
    [InlineData(PlotTheme.Light, "#000000")]
    [InlineData(PlotTheme.Dark, "#ffffff")]
    public void LabelsHaveTheColorOfTheAxesAndTheOpacityOfTheirLines(PlotTheme theme, string ink)
    {
        var layer = Mark.Contours((_, y) => y, new(0, 1), new(0, 1), 2, 2, [0.5]).WithKey("lines").WithColor(new(200, 10, 20, 255));
        Assert.Equal([(ink, null)], Find(layer));
        Assert.Equal([(ink, "0.4")], Find(layer.WithOpacity(0.4)));

        (string, string?)[] Find(Layer lines)
        {
            using var stream = new MemoryStream();
            Figure.Single(Panel.Create(lines)).WithTheme(theme).WriteSvg(stream);
            stream.Position = 0;
            return [.. XDocument.Load(stream).Descendants().Where(element => element.Name.LocalName == "title" && element.Value == "0.5")
                .Select(title => title.Parent!).Where(element => element.Ancestors().Any(
                    part => part.Elements().Any(child => child.Attribute("stroke")?.Value == "#c80a14")))
                .SelectMany(element => element.DescendantsAndSelf()).Where(element => element.Attribute("fill") is not null)
                .Select(element => (element.Attribute("fill")!.Value, element.Attribute("fill-opacity")?.Value)).Distinct()];
        }
    }

    [Fact]
    public void TheCultureWritesTheLabelsAndUnsupportedOnesAreReported()
    {
        // The axes have no negative number, so only the level needs the sign.
        var figure = Figure.Single(Panel.Create(Mark.Contours((_, y) => -y, new(0, 1), new(0, 1), 2, 2, [-0.5]).WithKey("lines"))
            .WithX(Axis.Linear().WithMargin(0)).WithY(Axis.Linear().WithMargin(0))).Prepare(Token);
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        Assert.True(figure.TryLayout(_page, style, culture, out var layout, out var problems));
        Assert.Empty(problems);
        Assert.Equal("-0,5", Assert.Single(Levels(layout)).Text);

        culture.NumberFormat.NegativeSign = "漢";
        Assert.False(figure.TryLayout(_page, style, culture, out _, out problems));
        var problem = Assert.Single(problems);
        Assert.Equal(
            (PlotDiagnosticCode.UnsupportedLabel, "lines", "label", "漢0,5"),
            (problem.Code, problem.Layer, problem.Channel, problem.Label));
    }

    [Theory]
    // A blank sign would make both labels "1".
    [InlineData("", -1, 1)]
    // With this sign both would be "11".
    [InlineData("1", -1, 11)]
    public void LabelsThatWouldReadAlikeInACultureStayInvariant(string sign, double low, double high)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = sign;
        var figure = Figure.Single(Panel.Create(Mark.Contours((_, y) => y, new(-2, 12), new(-2, 12), 2, 2, [low, high]))).Prepare(Token);
        var layout = figure.Layout(new(640, 960), new TextStyle(DejaVuSans.Regular, 12), culture, Token);
        Assert.Equal(["-1", high.ToString(CultureInfo.InvariantCulture)], Levels(layout).Select(label => label.Text));
    }

    [Fact]
    public void ALabelWithoutRoomCannotStopTheLayout()
    {
        // The lines are too close together for labels, and the font has no such sign.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "漢";
        var figure = Figure.Single(Panel.Create(Mark.Contours((_, y) => -y, new(0, 1), new(0, 1), 2, 2, [-0.501, -0.5]))
            .WithX(Axis.Linear().WithMargin(0)).WithY(Axis.Linear().WithMargin(0))).Prepare(Token);
        Assert.True(figure.TryLayout(_page, new TextStyle(DejaVuSans.Regular, 12), culture, Token, out var layout, out var problems));
        Assert.Empty(Levels(layout));
        Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, Assert.Single(problems).Code);
    }

    [Theory]
    [InlineData(1e10, 1)]
    [InlineData(1e300, 1)]
    // The length of the ring is too large for a double.
    [InlineData(1.5e308, 0)]
    public void TheLargestPagesGiveAnAnswer(double side, int labels)
    {
        // The two lines across are in one place, so neither has room for a label anywhere.
        var ring = Mark.Contours((x, y) => Math.Sqrt((x * x) + (y * y)), new(-2, 2), new(-2, 2), 41, 41, [1]);
        var across = Mark.Contours((_, y) => y, new(-2, 2), new(-2, 2), 2, 2, [1.5]);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromMinutes(1));
        var layout = FigureLayout.Create(
            Figure.Single(Panel.Create(ring, across, across)).Prepare(Token), new(side, side), new FixedTextMeasurer(), out var problems, limit.Token);
        Assert.Equal(labels, Levels(layout!).Count());
        Assert.Equal(labels == 1 ? 2 : 3, problems.Count(problem => problem.Code == PlotDiagnosticCode.NotEnoughSpace));
    }

    [Fact]
    public void EachPanelOfAGridLabelsItsLines()
    {
        var panel = Panel.Create(Mark.Contours((_, y) => y, new(0, 1), new(0, 1), 2, 2, [0.5]));
        var layout = FigureLayout.Create(Figure.Grid(2, 2, panel, panel, null, panel).Prepare(Token), _page, new FixedTextMeasurer(), out var problems, Token)!;
        Assert.Empty(problems);
        Assert.All(layout.Panels.Zip(Levels(layout), (place, label) => (place, label)), item => FixedTextLayout.CheckPoint(
            new(item.place.X!.ToPosition(0.5), item.place.Y!.ToPosition(0.5)), Center(item.label)));
        Assert.Equal(3, Levels(layout).Count());
    }

    [Theory]
    [InlineData(new[] { 1, 1.5, -2, 0.001 }, new[] { "1", "1.5", "-2", "0.001" })]
    [InlineData(new[] { 0.1 + 0.2, 1.0 / 3, 2e6 / 3 }, new[] { "0.3", "0.3333", "666700" })]
    // An exact number of up to ten characters is not rounded.
    [InlineData(new[] { 1234567, 1234567.25, 12345678.25 }, new[] { "1234567", "1234567.25", "12350000" })]
    // Four digits would give two levels the same text.
    [InlineData(new[] { 0.123456789012, 0.123456999012 }, new[] { "0.1234568", "0.123457" })]
    [InlineData(new[] { 0.3333, 1.0 / 3 }, new[] { "0.3333", "0.33333" })]
    // The same form as on an axis.
    [InlineData(new[] { 1e-5, 1e9, 1e15, 2.5e-20, 0 }, new[] { "0.00001", "1000000000", "1e15", "2.5e-20", "0" })]
    [InlineData(new[] { double.MaxValue, -double.Epsilon }, new[] { "1.798e308", "-5e-324" })]
    public void ALabelIsShortAndTellsTheLevelsApart(double[] levels, string[] expected)
    {
        Assert.Equal(expected, ContourLevels.Write([.. levels]));
    }

    // A surface with three peaks and three dips.
    private static double Peaks(double x, double y) =>
        (3 * Math.Pow(1 - x, 2) * Math.Exp(-(x * x) - Math.Pow(y + 1, 2)))
        - (10 * ((x / 5) - Math.Pow(x, 3) - Math.Pow(y, 5)) * Math.Exp(-(x * x) - (y * y)))
        - (Math.Exp(-Math.Pow(x + 1, 2) - (y * y)) / 3);

    private static PlotLayout Layout(Layer layer) => Layout(Panel.Create(layer));

    private static PlotLayout Layout(Panel panel)
    {
        var layout = Layout(panel, _page, out var problems);
        Assert.Empty(problems);
        return layout;
    }

    private static PlotLayout Layout(Panel panel, SizeD page, out ImmutableArray<PlotDiagnostic> problems)
    {
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(), page, new FixedTextMeasurer(), out problems, Token);
        Assert.NotNull(layout);
        return layout;
    }

    private static IEnumerable<PlacedLabel> Levels(PlotLayout layout) => layout.Labels.Where(label => label.Role == LabelRole.Level);

    private static PointD Center(PlacedLabel label) => new(label.Box.X + (label.Box.Width / 2), label.Box.Y + (label.Box.Height / 2));
}
