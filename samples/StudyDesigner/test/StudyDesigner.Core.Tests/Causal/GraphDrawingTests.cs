// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using static StudyDesigner.Core.Causal.CausalExamples;

#pragma warning disable CA5394 // The test graphs need a repeatable sequence, not a secure one.

namespace StudyDesigner.Core.Causal;

public class GraphDrawingTests
{
    [Fact]
    public void Places_FillTheDrawing_AndGoBack()
    {
        var drawing = GraphDrawing.Create(Tutored, null, 756);

        Assert.Equal((756, 372), (drawing.Width, drawing.Height));
        Assert.Equal((378, 42), Place(drawing, Grade));
        Assert.Equal((84, 330), (Place(drawing, Distance).X, Place(drawing, Reply).Y));
        var (x, y) = drawing.ToGraph(Place(drawing, Score).X, Place(drawing, Score).Y);
        Assert.Equal(Tutored.Graph[Score].X, x, 1e-12);
        Assert.Equal(Tutored.Graph[Score].Y, y, 1e-12);
        Assert.Equal((0, 1), drawing.ToGraph(-50, 5000));
    }

    [Fact]
    public void Find_GivesTheBoxAtAPoint()
    {
        var drawing = GraphDrawing.Create(Tutored, null, 756);

        Assert.Equal(Grade, drawing.Find(378 + 65, 42 - 23)!.Id);
        Assert.Null(drawing.Find(378 + 67, 42));
    }

    [Fact]
    public void Roles_SayWhatEachVariableIs() => Assert.Equal(
        ["Adjusted for", "Adjusted for", "", "Cause", "", "Outcome", "", "Not measured"],
        GraphDrawing.Create(Unmeasured, null, 756).Variables.Select(drawn => drawn.Role));

    [Fact]
    public void Arrows_StopAtTheBoxes()
    {
        var drawing = GraphDrawing.Create(Tutored, null, 756);

        Assert.Equal(9, drawing.Arrows.Length);
        Assert.All(drawing.Arrows, arrow =>
        {
            Assert.Null(drawing.Find(arrow.Start.X, arrow.Start.Y));
            Assert.Null(drawing.Find(arrow.Head[0].X, arrow.Head[0].Y));

            // The tip is at the box of the variable that the arrow affects, and not at the other one.
            var to = Place(drawing, arrow.To);
            Assert.InRange(double.Abs(arrow.Head[0].X - to.X), 0, 69 + 1e-9);
            Assert.InRange(double.Abs(arrow.Head[0].Y - to.Y), 0, 27 + 1e-9);
        });
    }

    [Theory]
    [InlineData(480)]
    [InlineData(756)]
    [InlineData(1100)]
    public void Labels_DoNotCoverEachOtherOrABox(double width)
    {
        foreach (var inputs in new[] { Tutored, Unmeasured })
        {
            var drawing = GraphDrawing.Create(inputs, null, width);
            var boxes = drawing.Variables.Select(GetBox)
                .Concat(drawing.Arrows.Select(arrow => arrow.LabelBounds)).ToList();
            for (var i = 0; i < boxes.Count; i++)
            {
                for (var j = int.Max(i + 1, drawing.Variables.Length); j < boxes.Count; j++)
                {
                    Assert.False(Overlap(boxes[i], boxes[j]), $"{boxes[i]} covers {boxes[j]} at width {width}.");
                }
            }
        }
    }

    [Fact]
    public void Colors_ShowTheBias_OnTop()
    {
        var inputs = Tutored with { Adjusted = [] };
        var analysis = new CausalAnalyst().Analyze(inputs, TestContext.Current.CancellationToken);
        var drawing = GraphDrawing.Create(inputs, analysis, 756);

        Assert.Equal([ArrowKind.Bias, ArrowKind.Bias], drawing.Arrows.TakeLast(2).Select(arrow => arrow.Kind));
        Assert.Equal(["The effect you asked about", "Open path that adds bias", "Other effects"], drawing.Legend.Select(entry => entry.Text));
    }

    // The window shows an edit at once and its colors a moment later. The buttons must not change their order then.
    [Fact]
    public void Labeled_KeepsItsOrder_WhenTheColorsChange()
    {
        var inputs = Tutored.WithGraph(Tutored.Graph.Add(Distance, Score, 0.2));
        var before = GraphDrawing.Create(inputs, Analyze(Tutored), 756);
        var after = GraphDrawing.Create(inputs, Analyze(inputs), 756);

        Assert.NotEqual(GetEnds(before.Arrows), GetEnds(after.Arrows));
        Assert.Equal(GetEnds(before.Labeled), GetEnds(after.Labeled));
        Assert.Equal(inputs.Graph.Arrows.Length, after.Labeled.Count());

        static CausalAnalysis Analyze(CausalInputs inputs) => new CausalAnalyst().Analyze(inputs, TestContext.Current.CancellationToken);

        static IEnumerable<(int, int)> GetEnds(IEnumerable<DrawnArrow> arrows) => arrows.Select(arrow => (arrow.From, arrow.To));
    }

    [Fact]
    public void NewArrow_ShowsTheLoopThatItWouldClose()
    {
        var drawing = GraphDrawing.Create(Tutored, null, 756, (Practice, Grade));

        Assert.Equal([(Grade, Tutoring), (Tutoring, Practice), (Practice, Grade)],
            drawing.Arrows.Where(arrow => arrow.Kind == ArrowKind.Loop).Select(arrow => (arrow.From, arrow.To)));
        Assert.Equal((true, "Loop"), (drawing.Arrows[^1].IsNew, drawing.Arrows[^1].Label));
        Assert.Equal(["Arrows in the loop", "Other effects"], drawing.Legend.Select(entry => entry.Text));

        var allowed = GraphDrawing.Create(Tutored, null, 756, (Grade, Practice)).Arrows[^1];
        Assert.Equal((true, ArrowKind.Other, ""), (allowed.IsNew, allowed.Kind, allowed.Label));
    }

    // Tutoring is at the left of the score, and the arrow between them is horizontal.
    [Fact]
    public void Grip_IsWhatAPersonTakesHoldOf()
    {
        var drawing = GraphDrawing.Create(Tutored, null, 756);
        var (x, y) = Place(drawing, Tutoring);
        var arrow = drawing.Arrows.Single(arrow => arrow.From == Tutoring && arrow.To == Score);
        var selected = GraphSelection.Arrow(Tutoring, Score);

        Assert.Equal(new(GripKind.Variable, Tutoring, Tutoring), Grip(x + 50, y));
        Assert.Equal(new(GripKind.Edge, Tutoring, Tutoring), Grip(x + 62, y));
        Assert.Equal(new(GripKind.Edge, Tutoring, Tutoring), Grip(x + 71, y));
        Assert.Equal(new(GripKind.Edge, Tutoring, Tutoring), Grip(x, y - 24));
        Assert.Equal(new(GripKind.Arrow, Tutoring, Score), Grip(x + 90, y + 5));
        Assert.Equal(new(GripKind.Arrow, Tutoring, Score), Grip(arrow.LabelBounds.X + 1, arrow.LabelBounds.Y + 1));
        Assert.Null(Grip(5, 5));

        // The selected arrow has ends.
        Assert.Equal(new(GripKind.ArrowStart, Tutoring, Score), Grip(arrow.Start.X, y, selected));
        Assert.Equal(new(GripKind.ArrowEnd, Tutoring, Score), Grip(arrow.Head[0].X, y, selected));

        GraphGrip? Grip(double left, double top, GraphSelection? selection = null) =>
            drawing.GetGrip(left, top, selection ?? GraphSelection.None);
    }

    [Fact]
    public void BoxesThatTouch_HaveNoArrow()
    {
        var inputs = Ask("T>Y");
        Assert.Empty(GraphDrawing.Create(inputs, null, 756).Arrows);
        Assert.Single(GraphDrawing.Create(inputs with { Graph = inputs.Graph.Move(0, 0, 0) }, null, 756).Arrows);
    }

    public static TheoryData<string, CausalGraph> CrowdedGraphs => new()
    {
        { "A chain of 6", GetChain(6) },
        { "A chain of 15", GetChain(15) },
        { "A layer of 15", GetGraph(15, (_, _) => false) },
        { "One cause of 14 variables", GetGraph(15, (from, _) => from == 0) },
        { "Every arrow that 15 variables can have", GetGraph(15, (_, _) => true) },

        // The layout puts the short names close together.
        { "Short names between long ones", GetGraph(15, (_, _) => false, id => id % 3 == 0 ? GetLongName(id) : $"V{id}") },
        { "Two short names beside long ones", GetGraph(6, (_, _) => false, id => id > 1 ? GetLongName(id) : $"V{id}") },
    };

    [Theory]
    [MemberData(nameof(CrowdedGraphs), DisableDiscoveryEnumeration = true)]
    public void ArrangedGraph_ShowsEveryArrow_AndFindsEveryBox(string name, CausalGraph graph)
    {
        foreach (var width in new[] { 480, 756, 2500 })
        {
            CheckArranged($"{name} at width {width}", graph, width);
        }
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.15)]
    [InlineData(0.4)]
    public void AnyArrangedGraph_ShowsEveryArrow_AndFindsEveryBox(double density)
    {
        var random = new Random(1);
        for (var i = 0; i < 10; i++)
        {
            var graph = GetGraph(random.Next(6, 16), (_, _) => random.NextDouble() < density,
                id => random.Next(2) == 0 ? GetLongName(id) : $"V{id}");
            CheckArranged($"Graph {i}", graph, 756);
        }
    }

    [Theory]
    [InlineData(6)]
    [InlineData(15)]
    public void Chain_HasRoomForItsEffects(int length)
    {
        var drawing = Draw(GetChain(length).Arrange());

        Assert.Equal(length - 1, drawing.Labeled.Count());
        for (var i = 0; i < drawing.Arrows.Length; i++)
        {
            var label = drawing.Arrows[i].LabelBounds;
            Assert.All(drawing.Variables, drawn => Assert.False(Overlap(label, GetBox(drawn))));
            Assert.All(drawing.Arrows.Take(i), arrow => Assert.False(Overlap(label, arrow.LabelBounds)));
        }
    }

    [Fact]
    public void SmallGraph_KeepsTheUsualSize()
    {
        foreach (var graph in new[] { GetChain(5), GetGraph(5, (_, _) => false), Tutored.Graph })
        {
            var drawing = Draw(graph.Arrange());

            Assert.Equal((756, 372), (drawing.Width, drawing.Height));
            Assert.Equal(graph.Arrows.Length, drawing.Labeled.Count());
        }
    }

    [Fact]
    public void Size_StaysTheSame_WhileAVariableMoves()
    {
        foreach (var graph in new[] { GetChain(15).Arrange(), GetGraph(15, (_, _) => false).Arrange() })
        {
            var before = Draw(graph);
            var (from, to) = (before.Variables[3], before.Variables[11]);
            var gesture = new GraphGesture(before.GetGrip(from.X, from.Y, GraphSelection.None)!, from.X, from.Y);

            // The variable goes to the middle of another one, and a little beyond it.
            foreach (var (x, y) in new[] { ((from.X + to.X) / 2, (from.Y + to.Y) / 2), (to.X, to.Y), (to.X + 30, to.Y + 20) })
            {
                var inputs = gesture.MoveTo(x, y).Preview(before, new() { Graph = graph });
                var after = GraphDrawing.Create(inputs, null, 756);

                Assert.Equal((before.Width, before.Height), (after.Width, after.Height));
                Assert.Equal(x, after.Variables[3].X, 1e-9);
                Assert.Equal(y, after.Variables[3].Y, 1e-9);
                Assert.Equal(before.Variables.RemoveAt(3), after.Variables.RemoveAt(3));
                Assert.NotNull(after.Find(x, y));
            }
        }
    }

    // A person can add an arrow between neighbors without another Arrange. The gap between them is narrow.
    [Theory]
    [InlineData("A B C D Prior_grade", 5)]
    [InlineData("V1 V2 V3 V4 V5 V6 V7 V8 V9 V10 V11 V12 V13 V14 V15", 15)]
    public void NewArrowBetweenNeighbors_IsDrawn(string variables, int count)
    {
        var graph = GraphFile.Read($"dag {{ {variables} }}").Inputs.Graph;
        var row = graph.Variables.OrderBy(variable => variable.X).Select(variable => variable.Id).ToList();
        for (var i = 1; i < count; i++)
        {
            var drawing = Draw(graph.Add(row[i - 1], row[i], -0.2));
            var arrow = Assert.Single(drawing.Labeled);
            var label = arrow.LabelBounds;
            var (x, y) = (label.X + (label.Width / 2), label.Y + (label.Height / 2));

            Assert.Equal("\u22120.20", arrow.Label);
            Assert.Null(drawing.Find(arrow.Start.X, arrow.Start.Y));
            Assert.Null(drawing.Find(arrow.Head[0].X, arrow.Head[0].Y));
            Assert.True(arrow.Start.X < arrow.End.X && arrow.End.X < arrow.Head[0].X);
            Assert.All(drawing.Variables, drawn => Assert.False(Overlap(label, GetBox(drawn))));
            Assert.Equal(new(GripKind.Arrow, row[i - 1], row[i]), drawing.GetGrip(x, y, GraphSelection.None));
        }
    }

    // A name can hold these line breaks, and the layout then makes its layer higher. The boxes stay as high as the others.
    [Theory]
    [InlineData('\u2028')]
    [InlineData('\u2029')]
    public void NamesWithLineBreaks_KeepTheLayersApart(char lineBreak)
    {
        var chain = GetGraph(8, (from, to) => to == from + 1, id => id < 2 ? $"V{id}" : $"V{id}{lineBreak}test{lineBreak}test");

        CheckArranged("A chain with line breaks", GraphFile.Read(GraphFile.Write(new() { Graph = chain })).Inputs.Graph, 756);
        Assert.All(chain.Arrange().Variables, variable => Assert.Equal(variable.Id / 7.0, variable.Y, 1e-12));
    }

    // A box that goes away must not push the others together, or their arrows would disappear.
    [Fact]
    public void Arrows_StayWhenAVariableGoes()
    {
        var graph = GetChain(15).Arrange().Remove(7).Remove(4);

        Assert.Equal(10, graph.Arrows.Length);
        Assert.Equal(10, Draw(graph).Arrows.Length);
        Assert.Equal(10, Draw(graph.Rename(0, "Start").SetEffect(0, 1, 0.5).Remove(0, 1).Add(0, 1, 0.1).SetMeasured(0, false)).Arrows.Length);
    }

    private static void CheckArranged(string name, CausalGraph graph, double width)
    {
        graph = graph.Arrange();
        var drawing = GraphDrawing.Create(new() { Graph = graph }, null, width);

        Assert.True(graph.Arrows.Length == drawing.Arrows.Length, $"{name}: {drawing.Arrows.Length} of {graph.Arrows.Length} arrows.");
        Assert.All(drawing.Arrows, arrow => Assert.Equal("0.30", arrow.Label));
        Assert.Equal(graph.Arrows.Length, drawing.Labeled.Count());
        Assert.All(drawing.Variables, drawn => Assert.Equal(drawn.Variable, drawing.Find(drawn.X, drawn.Y)));
        Assert.All(drawing.Variables, drawn =>
        {
            var box = GetBox(drawn);
            Assert.All(drawing.Variables, other => Assert.False(other != drawn && Overlap(box, GetBox(other)),
                $"{name}: {drawn.Variable.Name} touches {other.Variable.Name}."));
            Assert.True(box.X >= 0 && box.Y >= 0 && box.Right <= drawing.Width && box.Bottom <= drawing.Height, $"{name}: {box}");
        });

        // Fifteen boxes side by side need this much. Names of different lengths must not make the drawing wider.
        Assert.InRange(drawing.Width, width, double.Max(width, 2212 + 1e-9));
        Assert.InRange(drawing.Height, 372, 1260);
    }

    private static GraphDrawing Draw(CausalGraph graph) => GraphDrawing.Create(new() { Graph = graph }, null, 756);

    private static CausalGraph GetChain(int length) => GetGraph(length, (from, to) => to == from + 1);

    private static CausalGraph GetGraph(int count, Func<int, int, bool> hasArrow, Func<int, string>? getName = null) => CausalGraph.Create(
        Enumerable.Range(0, count).Select(id => new GraphVariable(id, getName?.Invoke(id) ?? $"V{id}", true, 0.5, 0.5)),
        from cause in Enumerable.Range(0, count)
        from effect in Enumerable.Range(cause + 1, count - cause - 1)
        where hasArrow(cause, effect)
        select new GraphArrow(cause, effect, 0.3));

    private static string GetLongName(int id) => $"{id:00} {new string('W', CausalGraph.LongestName - 3)}";

    private static RectD GetBox(DrawnVariable drawn) => new(drawn.X - 66, drawn.Y - 24, 132, 48);

    private static bool Overlap(RectD first, RectD second) =>
        first.X < second.Right && second.X < first.Right && first.Y < second.Bottom && second.Y < first.Bottom;

    private static (double X, double Y) Place(GraphDrawing drawing, int id) =>
        drawing.Variables.Where(drawn => drawn.Variable.Id == id).Select(drawn => (drawn.X, drawn.Y)).Single();
}
