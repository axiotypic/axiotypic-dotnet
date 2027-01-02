// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using static StudyDesigner.Core.Causal.CausalExamples;

#pragma warning disable CA5394 // The test graphs need a repeatable sequence, not a secure one.

namespace StudyDesigner.Core.Causal;

public class CausalGraphTests
{
    private static CausalGraph Graph => Tutored.Graph;

    [Fact]
    public void Loop_IsRefused_AndExplained()
    {
        var problem = Graph.GetArrowProblem(Practice, Grade);

        Assert.Equal("This would make a loop", problem!.Title);
        Assert.Equal("Prior grade affects tutoring, tutoring affects practice and practice would affect prior grade.", problem.Message);
        Assert.Equal([(Grade, Tutoring), (Tutoring, Practice), (Practice, Grade)], problem.Loop);
        Assert.Throws<ArgumentException>("to", () => Graph.Add(Practice, Grade, 0.2));
    }

    [Fact]
    public void Arrow_IsRefused_ToItselfAndTwice()
    {
        Assert.Equal("An arrow needs two variables", Graph.GetArrowProblem(Grade, Grade)!.Title);
        Assert.Equal("This arrow is there already", Graph.GetArrowProblem(Grade, Tutoring)!.Title);
        Assert.Null(Graph.GetArrowProblem(Grade, Practice));
    }

    [Fact]
    public void Reconnect_KeepsTheEffect_UnlessItMakesALoop()
    {
        var turned = Graph.Reconnect(Graph.Find(Grade, Tutoring)!, Tutoring, Grade);

        Assert.Null(turned.Find(Grade, Tutoring));
        Assert.Equal(0.4, turned.Find(Tutoring, Grade)!.Effect);
        Assert.Equal(0.4, Graph.Reconnect(Graph.Find(Grade, Tutoring)!, Grade, Practice).Find(Grade, Practice)!.Effect);

        // Tutoring also affects the score through practice, so the arrow between them cannot turn round.
        var arrow = Graph.Find(Tutoring, Score)!;
        Assert.Equal("This would make a loop", Graph.GetReconnectProblem(arrow, Score, Tutoring)!.Title);
        Assert.Throws<ArgumentException>("to", () => Graph.Reconnect(arrow, Score, Tutoring));

        // The arrow does not stand in its own way.
        Assert.Null(Graph.GetReconnectProblem(arrow, Tutoring, Score));
    }

    [Fact]
    public void Remove_TakesTheArrowsWithTheVariable()
    {
        var graph = Graph.Remove(Practice);

        Assert.Null(graph.Find(Practice));
        Assert.Equal(7, graph.Arrows.Length);
        Assert.DoesNotContain(graph.Arrows, arrow => arrow.From == Practice || arrow.To == Practice);
        Assert.Equal(9, Graph.Arrows.Length);
    }

    [Theory]
    [InlineData("", "Enter a name.")]
    [InlineData("  ", "Enter a name.")]
    [InlineData(" SCORE ", "Another variable has this name.")]
    [InlineData("Two\nlines", "Enter a name on one line.")]
    [InlineData("Two\u2028lines", "Enter a name on one line.")]
    [InlineData("Two\u2029lines", "Enter a name on one line.")]
    [InlineData("12345678901234567890123456789012345678901", "Enter up to 40 characters.")]
    [InlineData(" prior GRADE ", null)]
    [InlineData("Age", null)]
    public void Name_HasRules(string name, string? problem)
    {
        ArgumentNullException.ThrowIfNull(name);
        Assert.Equal(problem, Graph.GetNameProblem(Grade, name));
        if (problem is null)
        {
            Assert.Equal(name.Trim(), Graph.Rename(Grade, name)[Grade].Name);
        }
        else
        {
            Assert.Throws<ArgumentException>(nameof(name), () => Graph.Rename(Grade, name));
        }
    }

    [Fact]
    public void AddVariable_FindsANameAndSpace_UntilTheGraphIsFull()
    {
        var graph = Graph;
        while (graph.HasSpace)
        {
            var (next, added) = graph.AddVariable();
            Assert.True(added.IsMeasured);
            Assert.All(graph.Variables, other => Assert.True(double.Hypot(other.X - added.X, other.Y - added.Y) > 0.1));
            graph = next;
        }

        Assert.Equal(CausalGraph.MostVariables, graph.Variables.Length);
        Assert.Equal(["New variable", "New variable 2", "New variable 3"], graph.Variables.Skip(7).Take(3).Select(added => added.Name));
        Assert.Throws<InvalidOperationException>(() => graph.AddVariable());
    }

    [Fact]
    public void Move_StaysInside()
    {
        var moved = Graph.Move(Grade, -3, 1.5)[Grade];

        Assert.Equal((0, 1), (moved.X, moved.Y));
        Assert.Equal((0.5, 0.5), (Graph.Move(Grade, double.NaN, double.NaN)[Grade].X, Graph.Move(Grade, double.NaN, double.NaN)[Grade].Y));
    }

    [Fact]
    public void Effect_AddsUpAllPaths()
    {
        // 0.12 directly and 0.4 times 0.2 through practice.
        Assert.Equal(0.2, Graph.GetEffect(Tutoring, Score), 1e-12);
        Assert.Equal(0, Graph.GetEffect(Score, Tutoring));

        // 0.4 directly, and 0.4 times 0.2 through tutoring.
        Assert.Equal(0.48, Graph.GetEffect(Grade, Score), 1e-12);
    }

    [Theory]
    [InlineData(2.1)]
    [InlineData(-2.1)]
    [InlineData(double.NaN)]
    public void Effect_HasLimits(double effect) =>
        Assert.Throws<ArgumentOutOfRangeException>(nameof(effect), () => Graph.SetEffect(Grade, Score, effect));

    [Fact]
    public void Arrange_PutsCausesAboveTheirEffects_AndFillsTheSpace()
    {
        var graph = Graph.Arrange();

        Assert.All(graph.Arrows, arrow => Assert.True(graph[arrow.From].Y < graph[arrow.To].Y));
        Assert.Equal((0, 1), (graph.Variables.Min(variable => variable.X), graph.Variables.Max(variable => variable.X)));
        Assert.Equal((0, 1), (graph.Variables.Min(variable => variable.Y), graph.Variables.Max(variable => variable.Y)));
        Assert.Equal(Graph.Arrows, graph.Arrows);
    }

    [Fact]
    public void Arrange_WorksForSmallGraphs()
    {
        var empty = CausalGraph.Create([], []);
        var (one, only) = empty.AddVariable();
        var (two, _) = one.AddVariable();

        Assert.Empty(empty.Arrange().Variables);
        Assert.Equal((0.5, 0.5), (only.X, only.Y));
        Assert.Same(one, one.Arrange());
        Assert.All(two.Arrange().Variables, variable => Assert.InRange(variable.Y, 0, 1));
    }

    // A row of long names is wider than any window. The names can also have characters that the font of a chart lacks.
    [Theory]
    [InlineData("Socioeconomic status in childhood ")]
    [InlineData("\u7b54\u6848 \ud83d\ude42 \u0634 ")]
    public void Arrange_WorksForNamesOfAnyKind(string name)
    {
        var last = CausalGraph.MostVariables - 1;
        var graph = CausalGraph.Create(
            Enumerable.Range(0, last + 1).Select(id => new GraphVariable(id, name + (char)('a' + id), true, 0, 0)),
            Enumerable.Range(0, last).Select(id => new GraphArrow(id, last, 0.1))).Arrange();

        Assert.Equal(1, graph[last].Y);
        Assert.Equal(last, graph.Variables.Where(variable => variable.Y < 1).Select(variable => (variable.X, variable.Y)).Distinct().Count());
    }

    // A box that covers another one hides its name, and boxes that touch have no arrow. In the last graph, the two variables in the
    // middle are close together only because the row above them is long.
    [Theory]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(6, 1)]
    [InlineData(7, 1)]
    [InlineData(13, 1)]
    [InlineData(6, 2)]
    public void Arrange_KeepsTheBoxesApart_InTheNarrowestDrawing(int causes, int middle)
    {
        var last = causes + middle;
        var arrows = from cause in Enumerable.Range(0, causes)
                     from effect in Enumerable.Range(causes, middle + 1)
                     select new GraphArrow(cause, effect, 0.1);
        var graph = CausalGraph.Create(Enumerable.Range(0, last + 1).Select(id => new GraphVariable(id, "V" + id, true, 0, 0)),
            arrows.Concat(Enumerable.Range(causes, middle).Select(id => new GraphArrow(id, last, 0.1)))).Arrange();

        Assert.All(graph.Arrows, arrow => Assert.True(graph[arrow.From].Y < graph[arrow.To].Y));
        CheckSpace(graph, GraphDrawing.SmallestWidth);
    }

    // A long path needs many lines, and the drawing has to be high enough for them.
    [Theory]
    [InlineData(5, 372)]
    [InlineData(6, 444)]
    [InlineData(CausalGraph.MostVariables, 1092)]
    public void Arrange_LeavesSpaceForEachArrowOfALongPath(int count, double height)
    {
        var graph = GetChain(count).Arrange();

        Assert.Equal(height, GraphDrawing.Create(new() { Graph = graph }, null, 756).Height);
        CheckSpace(graph, 756);
    }

    [Fact]
    public void Arrange_LeavesSpaceInAnyGraph()
    {
        var random = new Random(20270101);
        for (var i = 0; i < 200; i++)
        {
            var (count, share) = (random.Next(2, CausalGraph.MostVariables + 1), random.NextDouble());
            var arrows = from cause in Enumerable.Range(0, count)
                         from effect in Enumerable.Range(cause + 1, count - 1 - cause)
                         where random.NextDouble() < share
                         select new GraphArrow(cause, effect, 0.1);
            CheckSpace(CausalGraph.Create(Enumerable.Range(0, count).Select(id => new GraphVariable(id, "V" + id, true, 0, 0)), arrows)
                .Arrange(), GraphDrawing.SmallestWidth);
        }
    }

    // The graph that is left has shorter paths. A lower drawing would push the other boxes together, and their arrows would go.
    [Theory]
    [InlineData(6)]
    [InlineData(10)]
    [InlineData(CausalGraph.MostVariables)]
    public void Arrows_StayWhenAPartOfALongPathGoes(int count)
    {
        var graph = GetChain(count).Arrange();
        var middle = count / 2;
        var height = GraphDrawing.GetHeight(graph);

        foreach (var less in new[]
        {
            graph.Remove(middle, middle + 1), graph.Remove(middle), graph.RemoveCauses(middle),
            graph.Remove(middle).Rename(0, "Start").SetEffect(0, 1, 0.5).SetMeasured(0, false).Move(0, 0.4, 0).AddVariable().Graph,
        })
        {
            Assert.Equal(height, GraphDrawing.GetHeight(less));
            CheckSpace(less, 756);
        }

        // Only a new arrangement needs less.
        Assert.True(GraphDrawing.GetHeight(graph.Remove(middle, middle + 1).Arrange()) < height);
    }

    // More variables also make the drawing higher, whatever their arrows are. These two boxes are as close as an arrow allows.
    [Fact]
    public void Arrow_StaysWhenAnotherVariableGoes()
    {
        var graph = CausalGraph.Create(
            Enumerable.Range(0, 8).Select(id => new GraphVariable(id, "V" + id, true, id < 2 ? 0 : 1, id == 1 ? 0.2 : 0)),
            [new(0, 1, 0.3)]);

        Assert.Single(GraphDrawing.Create(new() { Graph = graph }, null, 756).Arrows);
        Assert.Single(GraphDrawing.Create(new() { Graph = graph.Remove(7) }, null, 756).Arrows);
    }

    // The effects of a path go in the gaps between its boxes, which are little higher than an effect.
    [Theory]
    [InlineData(6)]
    [InlineData(CausalGraph.MostVariables)]
    public void EffectsOfALongPath_CoverNoBox(int count)
    {
        var drawing = GraphDrawing.Create(new() { Graph = GetChain(count).Arrange() }, null, 756);

        Assert.Equal(count - 1, drawing.Labeled.Count());
        Assert.All(drawing.Labeled, arrow => Assert.DoesNotContain(drawing.Variables, drawn => Overlap(arrow.LabelBounds, drawn)));
    }

    // The two variables in the middle are as close as Arrange puts them. A person can add an arrow between them without another Arrange.
    [Fact]
    public void NewArrowBetweenCloseBoxes_IsDrawn()
    {
        var graph = CausalGraph.Create(Enumerable.Range(0, 9).Select(id => new GraphVariable(id, "V" + id, true, 0, 0)),
            from cause in Enumerable.Range(0, 6) from effect in Enumerable.Range(6, 3) select new GraphArrow(cause, effect, 0.1))
            .Arrange().Move(6, 0, 1).Move(7, GraphDrawing.SmallestStep, 1).Move(8, 1, 1).Add(6, 7, -0.2);
        var drawing = GraphDrawing.Create(new() { Graph = graph }, null, GraphDrawing.SmallestWidth);
        var arrow = drawing.Arrows.Single(arrow => (arrow.From, arrow.To) == (6, 7));
        var label = arrow.LabelBounds;

        Assert.Null(drawing.Find(arrow.Start.X, arrow.Start.Y));
        Assert.Null(drawing.Find(arrow.Head[0].X, arrow.Head[0].Y));
        Assert.True(arrow.Start.X < arrow.End.X && arrow.End.X < arrow.Head[0].X);
        Assert.DoesNotContain(drawing.Variables, drawn => Overlap(label, drawn));
        Assert.Equal(new(GripKind.Arrow, 6, 7),
            drawing.GetGrip(label.X + (label.Width / 2), label.Y + (label.Height / 2), GraphSelection.None));

        // Both ends are in reach of each other, so a person takes hold of the nearer one.
        var selected = GraphSelection.Arrow(6, 7);
        Assert.Equal(new(GripKind.ArrowStart, 6, 7), drawing.GetGrip(arrow.Start.X, arrow.Start.Y, selected));
        Assert.Equal(new(GripKind.ArrowEnd, 6, 7), drawing.GetGrip(arrow.Head[0].X, arrow.Head[0].Y, selected));
    }

    // The effect has no space between the boxes. At the top or the bottom of the drawing, it has space on one side only.
    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(0, 1, 0)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, 0)]
    public void EffectBetweenCloseBoxes_IsInsideTheDrawing(double y, int from, int to)
    {
        var graph = CausalGraph.Create(
            [new(0, "A", true, 0, y), new(1, "B", true, GraphDrawing.SmallestStep, y)], [new(from, to, 0.3)]);
        var drawing = GraphDrawing.Create(new() { Graph = graph }, null, GraphDrawing.SmallestWidth);
        var label = Assert.Single(drawing.Arrows).LabelBounds;

        Assert.DoesNotContain(drawing.Variables, drawn => Overlap(label, drawn));
        Assert.True(label.X >= 0 && label.Right <= drawing.Width);
        Assert.True(label.Y >= 0 && label.Bottom <= drawing.Height);
    }

    // A third box can take the space below the first two. The effect then has free space a little to the left.
    [Theory]
    [InlineData(0, 0.23)]
    [InlineData(0, 0.2)]
    [InlineData(1, 0.77)]
    [InlineData(1, 0.8)]
    public void EffectBetweenCloseBoxes_AvoidsAThirdBox(double y, double third)
    {
        var drawing = DrawCloseBoxes(1, y, 0.45, third);
        var label = Assert.Single(drawing.Arrows).LabelBounds;

        Assert.DoesNotContain(drawing.Variables, drawn => Overlap(label, drawn));
        Assert.True(label.Y >= 0 && label.Bottom <= drawing.Height);
        Assert.Equal(GripKind.Arrow, GetGripOfEffect(drawing));
    }

    // Some places of the third box leave no free space. A person can still select the effect there.
    [Theory]
    [InlineData(1)]
    [InlineData(1.05)]
    [InlineData(1.15)]
    public void EffectBetweenCloseBoxes_CanBeSelected(double gap)
    {
        foreach (var y in new[] { 0, 1 })
        {
            for (var row = 9; row <= 20; row++)
            {
                for (var column = 0; column <= 20; column++)
                {
                    var (thirdX, distance) = (column / 20.0, row / 50.0);
                    var drawing = DrawCloseBoxes(gap, y, thirdX, double.Abs(y - distance));
                    Assert.True(GetGripOfEffect(drawing) == GripKind.Arrow, $"y {y}, third box at {thirdX}, {distance} away");
                }
            }
        }
    }

    private static GraphDrawing DrawCloseBoxes(double gap, double y, double thirdX, double thirdY) => GraphDrawing.Create(
        new()
        {
            Graph = CausalGraph.Create(
                [new(0, "A", true, 0, y), new(1, "B", true, gap * GraphDrawing.SmallestStep, y), new(2, "C", true, thirdX, thirdY)],
                [new(0, 1, 0.3)]),
        }, null, GraphDrawing.SmallestWidth);

    private static GripKind? GetGripOfEffect(GraphDrawing drawing)
    {
        var label = drawing.Arrows.Single().LabelBounds;
        return drawing.GetGrip(label.X + (label.Width / 2), label.Y + (label.Height / 2), GraphSelection.None)?.Kind;
    }

    [Fact]
    public void Create_RefusesPartsThatDoNotFit()
    {
        GraphVariable[] pair = [new(0, "A", true, 0, 0), new(1, "B", true, 1, 1)];

        Assert.Throws<ArgumentException>("variables", () => CausalGraph.Create([pair[0], pair[0] with { Name = "C" }], []));
        Assert.Throws<ArgumentException>("variables", () => CausalGraph.Create([pair[0], pair[1] with { Name = "a" }], []));
        Assert.Throws<ArgumentException>("variables", () => CausalGraph.Create(
            Enumerable.Range(0, 16).Select(id => new GraphVariable(id, "V" + id, true, 0, 0)), []));
        Assert.Throws<ArgumentException>("arrows", () => CausalGraph.Create(pair, [new(0, 2, 0.1)]));
        Assert.Throws<ArgumentException>("to", () => CausalGraph.Create(pair, [new(0, 1, 0.1), new(1, 0, 0.1)]));
    }

    private static CausalGraph GetChain(int count) => CausalGraph.Create(
        Enumerable.Range(0, count).Select(id => new GraphVariable(id, "V" + id, true, 0, 0)),
        Enumerable.Range(1, count - 1).Select(id => new GraphArrow(id - 1, id, 0.1)));

    private static bool Overlap(RectD label, DrawnVariable drawn) =>
        label.X < drawn.X + (GraphDrawing.BoxWidth / 2) && label.Right > drawn.X - (GraphDrawing.BoxWidth / 2)
        && label.Y < drawn.Y + (GraphDrawing.BoxHeight / 2) && label.Bottom > drawn.Y - (GraphDrawing.BoxHeight / 2);

    // Every arrow is there, its effect does not hide it, and no box covers another one.
    private static void CheckSpace(CausalGraph graph, double width)
    {
        var drawing = GraphDrawing.Create(new() { Graph = graph }, null, width);

        Assert.Equal(graph.Arrows.Length, drawing.Arrows.Length);
        Assert.All(drawing.Arrows, arrow => Assert.False(Covers(arrow.LabelBounds, arrow.Start) && Covers(arrow.LabelBounds, arrow.Head[0])));
        Assert.All(drawing.Variables, box => Assert.DoesNotContain(drawing.Variables, other => other != box
            && double.Abs(other.X - box.X) < GraphDrawing.BoxWidth && double.Abs(other.Y - box.Y) < GraphDrawing.BoxHeight));

        static bool Covers(RectD label, PointD point) =>
            point.X >= label.X && point.X <= label.Right && point.Y >= label.Y && point.Y <= label.Bottom;
    }
}
