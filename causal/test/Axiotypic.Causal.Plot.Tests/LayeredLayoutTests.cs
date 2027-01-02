// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed class LayeredLayoutTests
{
    private static readonly TextStyle Style = new(DejaVuSans.Regular, 16);
    private static readonly SizeD Page = new(500, 300);

    [Fact]
    public void EqualRanksUseVariableDeclarationOrderEvenWhenArrowsWereAddedInReverse()
    {
        var builder = new DagBuilder();
        var outcome = builder.AddObservedVariable("outcome");
        var left = builder.AddObservedVariable("z");
        var right = builder.AddObservedVariable("a");
        var cause = builder.AddLatentVariable("cause");
        builder.AddArrow(right, outcome);
        builder.AddArrow(left, outcome);
        builder.AddArrow(cause, right);
        builder.AddArrow(cause, left);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);
        var view = diagram.Layout(Page, Style);
        var repeat = diagram.Layout(Page, Style);

        Assert.Equal([outcome, left, right, cause], view.Nodes.Select(node => node.Variable));
        Assert.Equal(Page.Width / 2, view.Positions["cause"].X);
        Assert.Equal(150, view.Positions["z"].Y, 10);
        Assert.Equal(view.Positions["z"].Y, view.Positions["a"].Y);
        Assert.True(view.Positions["z"].X < view.Positions["a"].X);
        Assert.True(view.Nodes[1].Bounds.Right < view.Nodes[2].Bounds.X);
        Assert.Equal(view.Nodes.Select(node => node.Bounds), repeat.Nodes.Select(node => node.Bounds));
        Assert.Equal(view.Arrows.SelectMany(arrow => arrow.Points), repeat.Arrows.SelectMany(arrow => arrow.Points));
        Assert.Equal(DiagramTests.Svg(view), DiagramTests.Svg(repeat));

        Assert.Equal(4, view.Arrows.Length);
        foreach (var arrow in view.Arrows)
        {
            var source = view.Nodes.Single(node => node.Variable == arrow.From).Bounds;
            var target = view.Nodes.Single(node => node.Variable == arrow.To).Bounds;
            Assert.True(source.Bottom < target.Y);
            Assert.Equal(source.Bottom, arrow.Points[0].Y);
            Assert.InRange(arrow.Points[0].X, source.X, source.Right);
            Assert.Equal(target.Y, arrow.Points[^1].Y);
            Assert.InRange(arrow.Points[^1].X, target.X, target.Right);
        }

        Assert.Equal(2, view.Arrows.Where(arrow => arrow.To == outcome).Select(arrow => arrow.Points[^1]).Distinct().Count());
    }

    [Fact]
    public void LongLabelsKeepTheirFullAdvanceAndScaleWithTheCallersFont()
    {
        var builder = new DagBuilder();
        var first = builder.AddObservedVariable("x");
        builder.AddObservedVariable("y");
        const string Label = "Time spent on independent practice";
        var diagram = CausalPlot.Diagram(builder.Build()).WithLabel(first, Label);
        var small = diagram.Layout(Page, Style);
        var large = diagram.Layout(new SizeD(1000, 600), new TextStyle(DejaVuSans.Regular, 32));

        var measured = TextLayout.SingleLine(Label, Style, TestContext.Current.CancellationToken);
        Assert.True(small.Nodes[0].Bounds.Width >= measured.Advance);
        Assert.True(small.Nodes[0].Bounds.Right < small.Nodes[1].Bounds.X);
        Assert.Equal(2 * small.Nodes[0].Bounds.Width, large.Nodes[0].Bounds.Width, 10);
        Assert.Equal(2 * small.Nodes[0].Bounds.Height, large.Nodes[0].Bounds.Height, 10);
        Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(100, 300), Style));
        Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(500, 10), Style));
    }

    [Fact]
    public void LongArrowsPassOutsideIntermediateNodesAndUseDifferentLanes()
    {
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var study = builder.AddObservedVariable("study");
        var practice = builder.AddObservedVariable("practice");
        var result = builder.AddObservedVariable("result");
        builder.AddArrow(prior, study);
        builder.AddArrow(study, practice);
        builder.AddArrow(practice, result);
        builder.AddArrow(prior, result);
        builder.AddArrow(study, result);
        var graph = builder.Build();
        var view = CausalPlot.Diagram(graph).Layout(Page, Style);
        var direct = view.Arrows.Single(arrow => arrow.From == prior && arrow.To == result);
        var other = view.Arrows.Single(arrow => arrow.From == study && arrow.To == result);
        Assert.NotEqual(direct.Points[2].X, other.Points[2].X);
        foreach (var middle in view.Nodes[1..3])
        {
            var entry = direct.Points[2];
            var exit = direct.Points[3];
            Assert.True(entry.Y < middle.Bounds.Y && exit.Y > middle.Bounds.Bottom);
            Assert.Equal(entry.X, exit.X);
            Assert.True(entry.X < middle.Bounds.X || entry.X > middle.Bounds.Right);
        }
    }

    [Theory]
    [InlineData(10.2, true)]
    [InlineData(14.3, false)]
    public void ALongArrowFitsAtEitherPageEdgeWithExactlyOneEmOfClearance(double em, bool left)
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var b = builder.AddObservedVariable("b");
        var c = builder.AddObservedVariable("c");
        builder.AddArrow(a, b);
        builder.AddArrow(b, c);
        builder.AddArrow(a, c);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);

        var style = new TextStyle(DejaVuSans.Regular, em);
        var page = new SizeD(5 * em, 200);
        // The middle node is 3 em wide. Leave 1 em for the lane and a quarter em for the margin.
        var x = (left ? 2.75 : 2.25) * em;
        var layout = DagLayout.Layered(graph).Pin(b, x, 100);
        var view = diagram.WithLayout(layout).Layout(page, style);
        var direct = view.Arrows.Single(arrow => arrow.From == a && arrow.To == c);
        Assert.Equal(left ? em / 4 : page.Width - em / 4, direct.Points[2].X, 10);

        var tooClose = layout.Pin(b, x + (left ? -0.01 : 0.01), 100);
        Assert.Throws<InvalidOperationException>(() => diagram.WithLayout(tooClose).Layout(page, style));
    }

    [Fact]
    public void SavedPositionsAreCopiedAndMatchByOrdinalIdAcrossBuilders()
    {
        var builder = new DagBuilder();
        var root = builder.AddObservedVariable("A");
        var leaf = builder.AddObservedVariable("a");
        builder.AddArrow(root, leaf);
        var graph = builder.Build();
        var automatic = DagLayout.Layered(graph);
        var fixedRoot = automatic.Pin(root, x: 160, y: 40);
        var view = CausalPlot.Diagram(graph).WithLayout(fixedRoot).Layout(Page, Style);
        Assert.Equal(new PointD(160, 40), view.Positions["A"]);
        Assert.NotEqual(view.Positions["A"], CausalPlot.Diagram(graph).WithLayout(automatic).Layout(Page, Style).Positions["A"]);

        var copy = new DagBuilder();
        copy.AddArrow(copy.AddObservedVariable("A"), copy.AddObservedVariable("a"));
        var next = copy.Build();
        var saved = new Dictionary<string, PointD>(view.Positions, StringComparer.Ordinal);
        var restored = DagLayout.Layered(next).WithPositions(saved);
        saved.Clear();
        var repeat = CausalPlot.Diagram(next).WithLayout(restored).Layout(new SizeD(800, 600), Style);
        Assert.Equal(view.Nodes.Select(node => node.Center), repeat.Nodes.Select(node => node.Center));
        Assert.Equal(view.Arrows[0].Points, repeat.Arrows[0].Points);
        saved.Add("unknown", new PointD(10, 10));
        Assert.Throws<ArgumentException>(() => restored.WithPositions(saved));
    }

    [Fact]
    public void APageWithExactlyEnoughHeightCanReuseItsOwnPositions()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var b = builder.AddObservedVariable("b");
        var c = builder.AddObservedVariable("c");
        var d = builder.AddObservedVariable("d");
        builder.AddArrow(a, b);
        builder.AddArrow(b, c);
        builder.AddArrow(c, d);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);
        // Four 34.625 unit nodes, three gaps of 1.6 em and two margins of 0.25 em at 16 units per em.
        var page = new SizeD(200, 223.3);
        var view = diagram.Layout(page, Style);
        var saved = DagLayout.Layered(graph).WithPositions(view.Positions);
        var repeat = diagram.WithLayout(saved).Layout(page, Style);

        Assert.Equal(view.Nodes.Select(node => node.Center), repeat.Nodes.Select(node => node.Center));
        Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(200, 223.29), Style));
    }

    [Theory]
    [InlineData(256, 16, 15_400)]
    [InlineData(2_976, 12, 134_409, Traits = ["Tier", "Slow"])]
    public void ALongChainCanReuseItsPositionsOnTheChosenPage(int count, double em, double height)
    {
        var builder = new DagBuilder();
        var previous = builder.AddObservedVariable("v0");
        for (int i = 1; i < count; i++)
        {
            var next = builder.AddObservedVariable($"v{i}");
            builder.AddArrow(previous, next);
            previous = next;
        }

        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);
        var style = new TextStyle(DejaVuSans.Regular, em);
        var view = diagram.Layout(style);
        Assert.Equal(height, view.Picture.Size.Height);
        var saved = DagLayout.Layered(graph).WithPositions(view.Positions);
        var repeat = diagram.WithLayout(saved).Layout(view.Picture.Size, style);
        Assert.Equal(view.Positions, repeat.Positions);
        var tooShort = new SizeD(view.Picture.Size.Width, height - 0.01);
        Assert.Throws<InvalidOperationException>(() => diagram.WithLayout(saved).Layout(tooShort, style));
    }

    [Fact]
    public void AChainFarFromThePageOriginCanReuseItsPositionsButStillNeedsTheMinimumGap()
    {
        var builder = new DagBuilder();
        var first = builder.AddObservedVariable("v0");
        var second = builder.AddObservedVariable("v1");
        var third = builder.AddObservedVariable("v2");
        var last = builder.AddObservedVariable("v3");
        builder.AddArrow(first, second);
        builder.AddArrow(second, third);
        builder.AddArrow(third, last);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);
        var layout = DagLayout.Layered(graph).Pin(first, 100, 131_072.0125);
        var view = diagram.WithLayout(layout).Layout(Style);
        var saved = layout.WithPositions(view.Positions);
        var repeat = diagram.WithLayout(saved).Layout(view.Picture.Size, Style);
        Assert.Equal(view.Positions, repeat.Positions);

        var position = view.Positions["v1"];
        var tooClose = saved.Pin(second, position.X, position.Y - 0.01);
        Assert.Throws<InvalidOperationException>(() => diagram.WithLayout(tooClose).Layout(view.Picture.Size, Style));
    }

    [Fact]
    public void APageWithExactlyEnoughWidthCanReuseItsOwnPositions()
    {
        var builder = new DagBuilder();
        builder.AddObservedVariable("x");
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);
        var style = new TextStyle(DejaVuSans.Regular, 10.2);
        // A short label takes 3 em, with a quarter of an em at each edge.
        var page = new SizeD(3.5 * style.Size, 100);
        var view = diagram.Layout(page, style);
        var saved = DagLayout.Layered(graph).WithPositions(view.Positions);
        var repeat = diagram.WithLayout(saved).Layout(page, style);

        Assert.Equal(view.Positions["x"], repeat.Positions["x"]);
        Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(page.Width - 0.01, 100), style));
    }

    [Fact]
    public void PinsReserveSpaceAndConflictsAreReportedInsteadOfMovingNodes()
    {
        var builder = new DagBuilder();
        var left = builder.AddObservedVariable("left");
        var right = builder.AddObservedVariable("right");
        var graph = builder.Build();
        var layout = DagLayout.Layered(graph).Pin(left, 250, 150);
        var diagram = CausalPlot.Diagram(graph);
        var view = diagram.WithLayout(layout).Layout(Page, Style);
        Assert.Equal(new PointD(250, 150), view.Nodes[0].Center);
        Assert.True(view.Nodes[1].Bounds.Right < view.Nodes[0].Bounds.X || view.Nodes[1].Bounds.X > view.Nodes[0].Bounds.Right);
        var conflict = diagram.WithLayout(layout.Pin(right, 251, 150));
        var error = Assert.Throws<InvalidOperationException>(() => conflict.Layout(Page, Style));
        Assert.Contains("overlap", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => diagram.WithLayout(layout.Pin(right, 0, 40)).Layout(Page, Style));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.Pin(left, double.NaN, 0));

        builder.AddArrow(left, right);
        var connected = builder.Build();
        var reversed = DagLayout.Layered(connected).Pin(left, 100, 200).Pin(right, 200, 100);
        Assert.Throws<InvalidOperationException>(() => CausalPlot.Diagram(connected).WithLayout(reversed).Layout(Page, Style));
    }

    [Fact]
    public void EveryGraphOnFourOrderedVariablesFitsWithoutOverlap()
    {
        // Six possible forward arrows give 64 graphs, including the complete graph and four isolated nodes.
        for (int mask = 0; mask < 64; mask++)
        {
            var builder = new DagBuilder();
            DagVariable[] variables =
                [builder.AddObservedVariable("A"), builder.AddObservedVariable("B"), builder.AddObservedVariable("C"), builder.AddObservedVariable("D")];
            int bit = 1;
            for (int i = 0; i < variables.Length; i++)
            {
                for (int j = i + 1; j < variables.Length; j++)
                {
                    if ((mask & bit) != 0)
                    {
                        builder.AddArrow(variables[i], variables[j]);
                    }

                    bit <<= 1;
                }
            }

            var graph = builder.Build();
            var view = CausalPlot.Diagram(graph).Layout(Page, Style);
            Assert.Equal(variables, view.Nodes.Select(node => node.Variable));
            foreach (var node in view.Nodes)
            {
                var box = node.Bounds;
                Assert.True(box.X >= 0 && box.Right <= Page.Width && box.Y >= 0 && box.Bottom <= Page.Height);
                foreach (var other in view.Nodes)
                {
                    var next = other.Bounds;
                    Assert.True(node == other || box.Right < next.X || next.Right < box.X || box.Bottom < next.Y || next.Bottom < box.Y);
                }
            }

            var saved = DagLayout.Layered(graph).WithPositions(view.Positions);
            var restored = CausalPlot.Diagram(graph).WithLayout(saved).Layout(Page, Style);
            Assert.Equal(view.Nodes.Select(node => node.Center), restored.Nodes.Select(node => node.Center));
        }
    }

    [Fact]
    public void AnEmptyGraphHasNoInk()
    {
        var view = CausalPlot.Diagram(new DagBuilder().Build()).Layout(Page, Style);
        Assert.Empty(view.Nodes);
        Assert.Empty(view.Arrows);
        Assert.Null(view.Picture.InkBounds);
    }
}
