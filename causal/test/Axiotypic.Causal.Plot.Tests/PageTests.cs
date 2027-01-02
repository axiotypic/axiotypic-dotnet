// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

using System.Globalization;
using System.Text.RegularExpressions;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed partial class PageTests
{
    private const double Em = 14;
    private static readonly TextStyle Style = new(DejaVuSans.Regular, Em);

    [Theory]
    [InlineData(DiagramDirection.TopToBottom)]
    [InlineData(DiagramDirection.LeftToRight)]
    public void TheChosenPageIsTheSmallestForEveryGraphOnFourVariables(DiagramDirection direction)
    {
        int graphs = 0;
        foreach (var graph in CrossingOracle.OrderedGraphs(4))
        {
            var diagram = CausalPlot.Diagram(graph).WithLayout(DagLayout.Layered(graph).WithDirection(direction));
            var view = diagram.Layout(Style);
            CheckInside(view);
            CrossingTests.CheckClear(view);
            CheckSmallest(diagram, view.Picture.Size);
            Assert.Equal(view.Positions, diagram.Layout(view.Picture.Size, Style).Positions);
            graphs++;
        }

        Assert.Equal(64, graphs);
    }

    [Theory]
    [InlineData(DiagramDirection.TopToBottom)]
    [InlineData(DiagramDirection.LeftToRight)]
    public void TheErrorForASmallPageGivesTheSizeThatWorks(DiagramDirection direction)
    {
        var random = new Random(1238);
        int fitted = 0;
        for (int trial = 0; trial < 400; trial++)
        {
            var graph = CrossingTests.RandomGraph(random, count: random.Next(2, 9), density: random.NextDouble());
            var layout = DagLayout.Layered(graph).WithDirection(direction);
            int pins = random.Next(4);
            for (int i = 0; i < pins; i++)
            {
                layout = layout.Pin(graph.Variables[random.Next(graph.Variables.Count)], random.Next(30, 610), random.Next(20, 460));
            }

            var diagram = CausalPlot.Diagram(graph).WithLayout(layout);
            bool hasCaption = trial % 2 == 0;
            if (hasCaption)
            {
                diagram = diagram.Intervene(graph.Variables[0], value: 1);
            }

            var error = Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(20, 20), Style)).Message;
            if (PageSize.Match(error) is not { Success: true } match)
            {
                // These pins conflict on every page.
                Assert.Equal(error, Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(5_000, 5_000), Style)).Message);
                Assert.Equal(error, Assert.Throws<InvalidOperationException>(() => diagram.Layout(Style)).Message);
                continue;
            }

            var page = new SizeD(double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
            var view = diagram.Layout(page, Style);
            CheckInside(view);
            CrossingTests.CheckClear(view);
            Assert.Equal(page, diagram.Layout(Style).Picture.Size);
            CheckInside(diagram.Layout(new SizeD(page.Width + random.Next(200), page.Height + random.Next(200)), Style));
            if (!hasCaption)
            {
                CheckSmallest(diagram, page);
            }

            fitted += pins > 0 ? 1 : 0;
        }

        Assert.InRange(fitted, 100, 400);
    }

    [Theory]
    [InlineData(DiagramDirection.TopToBottom)]
    [InlineData(DiagramDirection.LeftToRight)]
    public void PinnedVariablesLeaveTheNarrowestPage(DiagramDirection direction)
    {
        // Variables with no arrows share one layer. Try each way to divide the free ones between the pinned ones.
        bool across = direction == DiagramDirection.TopToBottom;
        var random = new Random(217);
        for (int trial = 0; trial < 200; trial++)
        {
            var builder = new DagBuilder();
            DagVariable[] variables = [.. Enumerable.Range(0, 7).Select(i => builder.AddObservedVariable(new string('x', random.Next(1, 12)) + i))];
            var graph = builder.Build();
            var diagram = CausalPlot.Diagram(graph);
            // The nodes of a diagram that runs from left to right have equal heights, so pin these more closely.
            double[] sizes = [.. diagram.WithLayout(DagLayout.Layered(graph).WithDirection(direction)).Layout(Style).Nodes
                .Select(node => across ? node.Bounds.Width : node.Bounds.Height)];
            double first = random.Next(70, 300);
            double second = first + random.Next(130, 350);
            var layout = DagLayout.Layered(graph).WithDirection(direction)
                .Pin(variables[0], across ? first : 100, across ? 100 : first)
                .Pin(variables[1], across ? second : 100, across ? 100 : second);
            double[] room = [first - sizes[0] / 2 - Em - Em / 4, second - sizes[1] / 2 - first - sizes[0] / 2 - 2 * Em];

            double least = double.PositiveInfinity;
            for (int choice = 0; choice < 243; choice++)
            {
                double[] used = [-Em, -Em, 0];
                for (int i = 2, rest = choice; i < 7; i++, rest /= 3)
                {
                    used[rest % 3] += sizes[i] + Em;
                }

                if (used[0] <= room[0] && used[1] <= room[1])
                {
                    least = Math.Min(least, second + sizes[1] / 2 + used[2] + Em / 4);
                }
            }

            var view = diagram.WithLayout(layout).Layout(Style);
            Assert.Equal(Math.Ceiling(least), across ? view.Picture.Size.Width : view.Picture.Size.Height);
            CheckInside(view);
            CrossingTests.CheckClear(view);
        }
    }

    [Fact]
    public void TheChosenPageUsesTheNarrowerOfTheTwoSetsOfLayers()
    {
        var builder = new DagBuilder();
        var first = builder.AddObservedVariable("A");
        var middle = builder.AddObservedVariable("B");
        var other = builder.AddObservedVariable("C");
        var last = builder.AddObservedVariable("D");
        builder.AddArrow(first, middle);
        builder.AddArrow(first, last);
        builder.AddArrow(middle, last);
        builder.AddArrow(other, last);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);

        // Each node is 3 em wide here. With "other" beside "first", that layer has two nodes, one gap and two margins.
        var narrow = diagram.Layout(Style);
        Assert.Equal((3 + 1 + 3 + 0.5) * Em, narrow.Picture.Size.Width);
        Assert.Equal(narrow.Positions["A"].Y, narrow.Positions["C"].Y);

        // With "other" beside "middle", its arrow is shorter. The arrow from "first" to "last" needs another gap there.
        double wide = (3 + 1 + 3 + 1 + 0.5) * Em;
        var tight = diagram.Layout(new SizeD(wide - 1, 200), Style).Positions;
        Assert.Equal(tight["A"].Y, tight["C"].Y);
        var roomy = diagram.Layout(new SizeD(wide, 200), Style).Positions;
        Assert.Equal(roomy["B"].Y, roomy["C"].Y);
    }

    [Theory]
    [InlineData(DiagramDirection.TopToBottom, 20, 110)]
    [InlineData(DiagramDirection.TopToBottom, 100, 158)]
    [InlineData(DiagramDirection.LeftToRight, 25, 200)]
    [InlineData(DiagramDirection.LeftToRight, 140, 210)]
    public void ALongerLabelFitsBesideAPinNearThePageEdgeOrTheNextLayer(DiagramDirection direction, double first, double last)
    {
        var builder = new DagBuilder();
        var pinned = builder.AddObservedVariable("a");
        var free = builder.AddObservedVariable("b");
        var effect = builder.AddObservedVariable("c");
        builder.AddArrow(pinned, effect);
        builder.AddArrow(free, effect);
        var graph = builder.Build();
        bool down = direction == DiagramDirection.TopToBottom;
        var layout = DagLayout.Layered(graph).WithDirection(direction)
            .Pin(pinned, down ? 80 : first, down ? first : 80)
            .Pin(effect, down ? 80 : last, down ? last : 80);
        var diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(free, down ? "x\ny\nz" : "independent");

        // Centering the longer label on the pin would put it off the page or in the gap before the effect.
        var view = diagram.Layout(Style);
        Assert.Equal(first, down ? view.Positions["a"].Y : view.Positions["a"].X);
        Assert.Equal(last, down ? view.Positions["c"].Y : view.Positions["c"].X);
        var box = view.Nodes[1].Bounds;
        var next = view.Nodes[2].Bounds;
        Assert.True((down ? next.Y - box.Bottom : next.X - box.Right) >= 1.6 * Em - 1e-10);
        CheckInside(view);
        CrossingTests.CheckClear(view);
        var saved = diagram.WithLayout(layout.WithPositions(view.Positions)).Layout(view.Picture.Size, Style);
        Assert.Equal(view.Positions, saved.Positions);
    }

    [Fact]
    public void ACaptionGetsRoomForItsNormalSize()
    {
        var builder = new DagBuilder();
        var treatment = builder.AddObservedVariable("a");
        builder.AddArrow(treatment, builder.AddObservedVariable("b"));
        var graph = builder.Build();
        foreach (var direction in Enum.GetValues<DiagramDirection>())
        {
            var diagram = CausalPlot.Diagram(graph).WithLayout(DagLayout.Layered(graph).WithDirection(direction));
            var view = diagram.Intervene(treatment, value: 1).Layout(Style);
            var caption = DrawnText.Read(view).Single(text => text.Text == view.Caption);
            Assert.Equal(0.85 * Em, caption.Size, 6);
            Assert.DoesNotContain(view.Nodes, node => caption.Ink.Y < node.Bounds.Bottom && node.Bounds.Y < caption.Ink.Bottom);
            CheckInside(view);
            Assert.InRange(view.Picture.Size.Width, caption.Ink.Width + Em / 2, caption.Ink.Width + 2 * Em);

            // The same diagram on a page that is only large enough for the nodes has too little room for the caption.
            var small = diagram.Layout(Style).Picture.Size;
            Assert.Contains("caption", Assert.Throws<InvalidOperationException>(() =>
                diagram.Intervene(treatment, value: 1).Layout(small, Style)).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ACaptionClearsAnArrowThatSkipsAColumn()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var b = builder.AddObservedVariable("b");
        var c = builder.AddObservedVariable("c");
        builder.AddArrow(a, b);
        builder.AddArrow(b, c);
        builder.AddArrow(a, c);
        var graph = builder.Build();
        var layout = DagLayout.Layered(graph).WithDirection(DiagramDirection.LeftToRight)
            .Pin(a, 45, 30).Pin(b, 175, 30).Pin(c, 305, 30);
        var original = CausalPlot.Diagram(graph).WithLayout(layout);
        var diagram = original.Intervene(a, value: 1);

        // The direct arrow passes below b, in the wider of the two spaces beside the nodes.
        var chosen = diagram.Layout(Style);
        var page = new SizeD(350, 65);
        var fixedPage = diagram.Layout(page, Style);
        foreach (var view in new[] { chosen, fixedPage })
        {
            var caption = DrawnText.Read(view).Single(text => text.Text == view.Caption);
            var direct = Assert.Single(view.Arrows, arrow => arrow.From == a && arrow.To == c);
            Assert.True(caption.Ink.Bottom < direct.Points.Min(point => point.Y)
                || caption.Ink.Y > direct.Points.Max(point => point.Y));
            CheckInside(view);
        }

        Assert.Equal(0.85 * Em, DrawnText.Read(chosen).Single(text => text.Text == chosen.Caption).Size, 6);

        // Hiding the direct arrow frees the space below the nodes without moving them.
        var hidden = original.Intervene(c, value: 1).Layout(page, Style);
        Assert.Equal(fixedPage.Positions, hidden.Positions);
        Assert.Equal(0.85 * Em, DrawnText.Read(hidden).Single(text => text.Text == hidden.Caption).Size, 6);
    }

    [Fact]
    public void AChainFromLeftToRightIsWiderThanItIsHighAndEveryArrowPointsRight()
    {
        var builder = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, 5).Select(i => builder.AddObservedVariable($"step {i}"))];
        for (int i = 1; i < variables.Length; i++)
        {
            builder.AddArrow(variables[i - 1], variables[i]);
        }

        var graph = builder.Build();
        var view = CausalPlot.Diagram(graph).WithLayout(DagLayout.Layered(graph).WithDirection(DiagramDirection.LeftToRight)).Layout(Style);
        Assert.True(view.Picture.Size.Width > view.Picture.Size.Height);
        Assert.Equal(4, view.Arrows.Length);
        var nodes = view.Nodes.ToDictionary(node => node.Variable, node => node.Bounds);
        Assert.All(view.Arrows, arrow =>
        {
            var (from, to) = (nodes[arrow.From], nodes[arrow.To]);
            Assert.Equal((from.Right, to.X), (arrow.Points[0].X, arrow.Points[^1].X));
            Assert.All(arrow.Points, point => Assert.InRange(point.Y, from.Y, from.Bottom));
            Assert.All(arrow.Points.Zip(arrow.Points.Skip(1)), line => Assert.True(line.First.X < line.Second.X));
        });

        // An arrowhead is a filled triangle. It starts at the tip, and its other corners are to the left, above and below.
        var heads = DrawnText.Triangles(view);
        Assert.Equal(view.Arrows.Select(arrow => arrow.Points[^1]), heads.Select(head => head[0]), Near);
        Assert.All(heads, head => Assert.True(head[1].X < head[0].X && head[2].X == head[1].X
            && Math.Abs((head[1].Y + head[2].Y) / 2 - head[0].Y) < 0.001 && head[1].Y != head[2].Y));

        static bool Near(PointD first, PointD second) => Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y) < 0.002;
    }

    [Fact]
    public void BothDirectionsHaveTheSameCrossings()
    {
        foreach (var graph in CrossingOracle.OrderedGraphs(4))
        {
            var layout = DagLayout.Layered(graph);
            var down = CausalPlot.Diagram(graph).WithLayout(layout).Layout(Style);
            var right = CausalPlot.Diagram(graph).WithLayout(layout.WithDirection(DiagramDirection.LeftToRight)).Layout(Style);
            Assert.Equal(CrossingOracle.Count(down), CrossingOracle.Count(right));
            Assert.All(right.Arrows, arrow => Assert.True(right.Positions[arrow.From.Id].X < right.Positions[arrow.To.Id].X));
            Assert.Equal(down.Summary, right.Summary);
        }
    }

    [Fact]
    public void ACaptionReportsWhenThePageCannotGrowAtTheChosenScale()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var b = builder.AddObservedVariable("b");
        builder.AddArrow(a, b);
        var graph = builder.Build();
        var layout = DagLayout.Layered(graph).Pin(a, 50, 25).Pin(b, 50, 1e18);
        var diagram = CausalPlot.Diagram(graph).WithLayout(layout).Intervene(a, value: 1);
        var error = Assert.Throws<InvalidOperationException>(() => diagram.Layout(Style));
        Assert.Contains("caption", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AWideLayerKeepsItsPinAndFitsBeforeTheCrossingSearch()
    {
        var builder = new DagBuilder();
        var pin = builder.AddObservedVariable("x");
        var first = builder.AddObservedVariable("a");
        var second = builder.AddObservedVariable("b");
        for (int i = 0; i < 5_000; i++)
        {
            builder.AddObservedVariable($"v{i}");
        }

        var left = builder.AddObservedVariable("left");
        var right = builder.AddObservedVariable("right");
        builder.AddArrow(first, right);
        builder.AddArrow(second, left);
        var graph = builder.Build();
        var layout = DagLayout.Layered(graph).Pin(pin, 3_000, 40);
        var view = CausalPlot.Diagram(graph).WithLayout(layout).Layout(Style);
        Assert.Equal(new PointD(3_000, 40), view.Positions[pin.Id]);
        Assert.Equal(graph.Variables.Count, view.Nodes.Length);
        Assert.Equal(2, view.Arrows.Length);

        // The first order fits. Reducing crossings would swap one of these pairs.
        Assert.True(view.Positions[first.Id].X < view.Positions[second.Id].X);
        Assert.True(view.Positions[left.Id].X < view.Positions[right.Id].X);
        var top = view.Nodes.Where(node => node.Center.Y == 40).OrderBy(node => node.Center.X).ToArray();
        Assert.Equal(5_003, top.Length);
        Assert.All(top.Zip(top.Skip(1)), pair => Assert.True(pair.First.Bounds.Right < pair.Second.Bounds.X));
        CheckInside(view);
    }

    [Fact]
    public void AnEmptyGraphHasAPageAndAnUndefinedDirectionIsRefused()
    {
        var graph = new DagBuilder().Build();
        var view = CausalPlot.Diagram(graph).Layout(Style);
        Assert.Null(view.Picture.InkBounds);
        Assert.Throws<ArgumentNullException>(() => CausalPlot.Diagram(graph).Layout(null!));
        Assert.Throws<ArgumentOutOfRangeException>("direction", () => DagLayout.Layered(graph).WithDirection((DiagramDirection)2));
    }

    // Checks that a page one unit narrower or one unit shorter is refused.
    private static void CheckSmallest(DagDiagram diagram, SizeD page)
    {
        Assert.Equal((Math.Ceiling(page.Width), Math.Ceiling(page.Height)), (page.Width, page.Height));
        Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(page.Width - 1, page.Height), Style));
        Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(page.Width, page.Height - 1), Style));
    }

    // Checks that the page holds all of the outlines, routes and text.
    private static void CheckInside(DiagramLayout view)
    {
        var ink = view.Picture.InkBounds!.Value;
        Assert.True(ink.X >= 0 && ink.Y >= 0 && ink.Right <= view.Picture.Size.Width && ink.Bottom <= view.Picture.Size.Height, $"{ink} {view.Picture.Size}");
    }

    [GeneratedRegex(@"A page (\d+) units wide and (\d+) units high works\.$")]
    private static partial Regex PageSize { get; }
}
