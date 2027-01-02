// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed class CrossingTests
{
    private static readonly TextStyle Style = new(DejaVuSans.Regular, 14);
    private static readonly SizeD Page = new(640, 480);

    [Fact]
    public void EveryGraphOnFourVariablesHasTheFewestCrossings()
    {
        int graphs = 0;
        foreach (var graph in CrossingOracle.OrderedGraphs(4))
        {
            var view = CausalPlot.Diagram(graph).Layout(Page, Style);
            Assert.True(CrossingOracle.Count(view) == CrossingOracle.Fewest(graph, view), view.Summary);
            CheckClear(view);
            graphs++;
        }

        Assert.Equal(64, graphs);
    }

    [Fact]
    public void GraphsOnFiveVariablesHaveAtMostFivePercentMoreCrossingsThanTheFewest()
    {
        int graphs = 0;
        int found = 0;
        int fewest = 0;
        foreach (var graph in CrossingOracle.OrderedGraphs(5))
        {
            var view = CausalPlot.Diagram(graph).Layout(Page, Style);
            found += CrossingOracle.Count(view);
            fewest += CrossingOracle.Fewest(graph, view);
            CheckClear(view);
            graphs++;
        }

        Assert.Equal(1024, graphs);
        Assert.True(fewest > 0);
        Assert.InRange(found, fewest, 1.05 * fewest);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void VariablesMoveTowardTheirEffectsWhenThisShortensTheArrows(int count)
    {
        foreach (var graph in CrossingOracle.OrderedGraphs(count))
        {
            var view = CausalPlot.Diagram(graph).Layout(Page, Style);
            double[] layers = [.. view.Nodes.Select(node => node.Center.Y).Distinct().Order()];
            int[] ranks = [.. view.Nodes.Select(node => Array.IndexOf(layers, node.Center.Y))];
            DagVariable[] variables = [.. graph.Variables];
            var arrows = view.Arrows.Select(arrow =>
                (From: Array.IndexOf(variables, arrow.From), To: Array.IndexOf(variables, arrow.To))).ToArray();
            Assert.All(arrows, arrow => Assert.True(ranks[arrow.From] < ranks[arrow.To]));

            // The longest path sets the number of layers. Try every other way to put the variables in them.
            var depths = new int[count];
            foreach (var (from, to) in arrows.OrderBy(arrow => arrow.To))
            {
                depths[to] = Math.Max(depths[to], depths[from] + 1);
            }

            Assert.Equal(depths.Max() + 1, layers.Length);
            int shortest = int.MaxValue;
            var highest = (int[])depths.Clone();
            for (int code = 0; code < (int)Math.Pow(layers.Length, count); code++)
            {
                int[] trial = [.. Enumerable.Range(0, count).Select(i => code / (int)Math.Pow(layers.Length, i) % layers.Length)];
                if (arrows.All(arrow => trial[arrow.From] < trial[arrow.To]))
                {
                    int length = arrows.Sum(arrow => trial[arrow.To] - trial[arrow.From]);
                    if (length < shortest)
                    {
                        (shortest, highest) = (length, trial);
                    }
                    else if (length == shortest)
                    {
                        // Of two shortest layouts, taking the higher layer for each variable gives a third.
                        highest = [.. highest.Zip(trial, Math.Min)];
                    }
                }
            }

            Assert.Equal(shortest, arrows.Sum(arrow => ranks[arrow.To] - ranks[arrow.From]));
            Assert.Equal(highest, ranks);
        }
    }

    [Theory]
    [InlineData(DiagramDirection.TopToBottom)]
    [InlineData(DiagramDirection.LeftToRight)]
    public void RandomPinsStayInPlaceAndNoArrowPassesThroughAVariable(DiagramDirection direction)
    {
        var random = new Random(1237);
        int fitted = 0;
        for (int trial = 0; trial < 1_000; trial++)
        {
            var graph = RandomGraph(random, count: random.Next(3, 9), density: random.NextDouble());
            Dictionary<string, PointD> pins = [];
            for (int i = random.Next(1, 4); i > 0; i--)
            {
                pins[graph.Variables[random.Next(graph.Variables.Count)].Id] = new(random.Next(30, 610), random.Next(20, 460));
            }

            DiagramLayout view;
            try
            {
                view = Layout(graph, pins);
            }
            catch (InvalidOperationException)
            {
                // Random pins can put an effect above its cause.
                continue;
            }

            fitted++;
            Assert.All(pins, pin => Assert.Equal(pin.Value, view.Positions[pin.Key]));
            CheckClear(view);

            var saved = Layout(graph, view.Positions);
            Assert.Equal(view.Positions, saved.Positions);
            CheckClear(saved);
        }

        Assert.InRange(fitted, 200, 1_000);

        DiagramLayout Layout(Dag graph, IReadOnlyDictionary<string, PointD> positions) => CausalPlot.Diagram(graph)
            .WithLayout(DagLayout.Layered(graph).WithDirection(direction).WithPositions(positions)).Layout(Page, Style);
    }

    [Fact]
    public void PositionsWithEveryCauseInItsHighestLayerStillFit()
    {
        // With no saved positions, "late" goes beside "middle", which is just above its effect.
        var builder = new DagBuilder();
        var first = builder.AddObservedVariable("first");
        var late = builder.AddObservedVariable("late");
        var middle = builder.AddObservedVariable("middle");
        var last = builder.AddObservedVariable("last");
        builder.AddArrow(first, middle);
        builder.AddArrow(middle, last);
        builder.AddArrow(late, last);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);
        var free = diagram.Layout(Page, Style).Positions;
        Assert.Equal(free["middle"].Y, free["late"].Y);

        Dictionary<string, PointD> positions = new()
        {
            ["first"] = new(270, 60),
            ["late"] = new(370, 60),
            ["middle"] = new(320, 240),
            ["last"] = new(320, 420),
        };
        var view = diagram.WithLayout(DagLayout.Layered(graph).WithPositions(positions)).Layout(Page, Style);
        Assert.Equal(positions, view.Positions);
        CheckClear(view);
    }

    [Fact]
    public void AnArrowBetweenPinnedVariablesStaysNearAStraightLine()
    {
        var builder = new DagBuilder();
        var cause = builder.AddObservedVariable("cause");
        var middle = builder.AddObservedVariable("middle");
        var effect = builder.AddObservedVariable("effect");
        builder.AddArrow(cause, middle);
        builder.AddArrow(middle, effect);
        builder.AddArrow(cause, effect);
        var graph = builder.Build();
        var layout = DagLayout.Layered(graph).Pin(cause, 60, 60).Pin(middle, 500, 240).Pin(effect, 60, 420);
        var view = CausalPlot.Diagram(graph).WithLayout(layout).Layout(Page, Style);
        var arrow = Assert.Single(view.Arrows, arrow => arrow.From == cause && arrow.To == effect);
        Assert.All(arrow.Points, point => Assert.InRange(point.X, 40, 80));
    }

    [Fact]
    public void EqualGraphsHaveEqualLayouts()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            // Each builder makes new variables, so a layout that depended on their hash codes would change.
            var first = CausalPlot.Diagram(RandomGraph(new Random(seed), count: 15, density: 0.25)).Layout(new(4_000, 4_000), Style);
            var second = CausalPlot.Diagram(RandomGraph(new Random(seed), count: 15, density: 0.25)).Layout(new(4_000, 4_000), Style);
            Assert.Equal(first.Nodes.Select(node => node.Center), second.Nodes.Select(node => node.Center));
            Assert.Equal(first.Arrows.SelectMany(arrow => arrow.Points), second.Arrows.SelectMany(arrow => arrow.Points));
            Assert.Equal(first.Summary, second.Summary);
            CheckClear(first);
        }
    }

    [Theory]
    [InlineData(DiagramDirection.TopToBottom)]
    [InlineData(DiagramDirection.LeftToRight)]
    public void HidingOrHighlightingArrowsMovesNothing(DiagramDirection direction)
    {
        var random = new Random(1237);
        int hidden = 0;
        for (int trial = 0; trial < 100; trial++)
        {
            var graph = RandomGraph(random, count: 8, density: 0.4);
            var diagram = CausalPlot.Diagram(graph).WithLayout(DagLayout.Layered(graph).WithDirection(direction));
            var original = diagram.Layout(new(2_000, 1_000), Style);
            var treatment = graph.Variables[random.Next(1, 8)];
            var view = diagram.Intervene(treatment, value: 1).Layout(new(2_000, 1_000), Style);
            hidden += view.HiddenArrows.Length;
            Assert.Equal(original.Nodes.Select(node => node.Bounds), view.Nodes.Select(node => node.Bounds));
            var routes = view.Arrows.Concat(view.HiddenArrows).ToDictionary(arrow => (arrow.From, arrow.To), arrow => arrow.Points);
            Assert.All(original.Arrows, arrow => Assert.Equal(arrow.Points, routes[(arrow.From, arrow.To)]));

            if (!graph.IsDSeparated(graph.Variables[0], graph.Variables[7], [], out var trail))
            {
                var highlighted = diagram.Highlight(trail).Layout(new(2_000, 1_000), Style);
                Assert.Equal(original.Nodes.Select(node => node.Center), highlighted.Nodes.Select(node => node.Center));
                Assert.Equal(original.Arrows.SelectMany(arrow => arrow.Points), highlighted.Arrows.SelectMany(arrow => arrow.Points));
            }
        }

        Assert.True(hidden > 0);
    }

    [Fact]
    public void ADenseGraphThatReachesTheWorkLimitHasAClearLayout()
    {
        // Without the limit, the search takes more than half a minute on a graph of this size.
        var graph = RandomGraph(new Random(1), count: 50, density: 0.25);
        CheckClear(CausalPlot.Diagram(graph).Layout(new(20_000, 20_000), Style));
    }

    // Checks that no variables overlap and that no arrow passes through a variable that it does not join.
    internal static void CheckClear(DiagramLayout view)
    {
        foreach (var node in view.Nodes)
        {
            var box = node.Bounds;
            Assert.DoesNotContain(view.Nodes, other => other != node && box.X < other.Bounds.Right && other.Bounds.X < box.Right
                && box.Y < other.Bounds.Bottom && other.Bounds.Y < box.Bottom);
            Assert.DoesNotContain(view.Arrows, arrow => arrow.From != node.Variable && arrow.To != node.Variable
                && arrow.Points.Zip(arrow.Points.Skip(1)).Any(line => Enters(line.First, line.Second, box)));
        }
    }

    // Clips a line to a box. Something is left only if the line enters the box.
    private static bool Enters(PointD start, PointD end, RectD box)
    {
        double first = 0;
        double last = 1;
        return Clip(start.X, end.X - start.X, box.X, box.Right) && Clip(start.Y, end.Y - start.Y, box.Y, box.Bottom);

        bool Clip(double from, double change, double low, double high)
        {
            if (change == 0)
            {
                return from > low && from < high;
            }

            double enter = (low - from) / change;
            double leave = (high - from) / change;
            first = Math.Max(first, Math.Min(enter, leave));
            last = Math.Min(last, Math.Max(enter, leave));
            return first < last;
        }
    }

    internal static Dag RandomGraph(Random random, int count, double density)
    {
        var builder = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, count).Select(i => builder.AddObservedVariable($"v{i}"))];
        for (int to = 1; to < count; to++)
        {
            for (int from = 0; from < to; from++)
            {
                if (random.NextDouble() < density)
                {
                    builder.AddArrow(variables[from], variables[to]);
                }
            }
        }

        return builder.Build();
    }
}
