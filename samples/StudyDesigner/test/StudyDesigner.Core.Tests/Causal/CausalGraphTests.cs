// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Plot;
using Axiotypic.Plot;
using static StudyDesigner.Core.Causal.CausalExamples;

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
        Assert.Equal(default, one.WithRoom(900, 900).Arrange().Room);
        Assert.All(two.Arrange().Variables, variable => Assert.InRange(variable.Y, 0, 1));
    }

    [Fact]
    public void Arrange_KeepsTheUsualPage_WhenTheGraphFits()
    {
        GraphVariable[] variables = [new(0, "A", true, 0.5, 0.5), new(1, "B", true, 0.5, 0.5), new(2, "Longer name", true, 0.5, 0.5)];
        var graph = CausalGraph.Create(variables, []);
        var diagram = CausalPlot.Diagram(graph.ToDag());
        var style = Figure.DefaultTextStyle(14);

        // A page that only just fits has no space to spread the names out, so B has another place there.
        var usual = GetMiddle(diagram.Layout(new(800, 800), style));
        Assert.NotEqual(usual, GetMiddle(diagram.Layout(style)), 0.01);
        Assert.Equal(usual, graph.Arrange()[1].X, 1e-9);

        static double GetMiddle(DiagramLayout layout)
        {
            var (first, last) = (layout.Positions["A"].X, layout.Positions["Longer name"].X);
            return (layout.Positions["B"].X - first) / (last - first);
        }
    }

    // W is a wide letter. Accents pile up on an a, which makes a high name. The font of the diagram has no Chinese letters.
    [Theory]
    [InlineData('W')]
    [InlineData('\u0301')]
    [InlineData('\u6F22')]
    public void Arrange_HasSpaceForTheWidestLayer(char letter)
    {
        var graph = CausalGraph.Create(GetLongNames(letter), []).Arrange();

        // The names have one size, so the places are evenly spaced.
        Assert.All(graph.Variables, variable => Assert.Equal(variable.Id / 14.0, variable.X, 1e-9));
        Assert.All(graph.Variables, variable => Assert.Equal(0.5, variable.Y));
    }

    [Theory]
    [InlineData('W')]
    [InlineData('\u0301')]
    [InlineData('\u6F22')]
    public void Arrange_HasSpaceForTheLongestChain(char letter)
    {
        var graph = CausalGraph.Create(
            GetLongNames(letter), Enumerable.Range(1, 14).Select(id => new GraphArrow(id - 1, id, 0.1))).Arrange();

        Assert.All(graph.Variables, variable => Assert.Equal(0.5, variable.X));
        Assert.All(graph.Variables, variable => Assert.Equal(variable.Id / 14.0, variable.Y, 1e-9));
    }

    // The layout gives the short names much less space than the long one, but their boxes are as wide.
    [Fact]
    public void Arrange_MakesRoomBetweenShortNames_AndKeepsTheirOrder()
    {
        string[] names = ["A", "B", "C", new('W', CausalGraph.LongestName)];
        var graph = CausalGraph.Create(names.Select((name, id) => new GraphVariable(id, name, true, 0.5, 0.5)), []).Arrange();

        Assert.Equal((0, 1), (graph[0].X, graph[3].X));
        Assert.Equal(0.25, graph[1].X, 1e-9);
        Assert.Equal(0.5, graph[2].X, 1e-9);
        Assert.Equal(752, graph.Room.Width, 1e-9);
        Assert.Equal(0, graph.Room.Height);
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

    // Fifteen names of 40 characters, the most that a graph can have.
    private static IEnumerable<GraphVariable> GetLongNames(char letter) => Enumerable.Range(0, CausalGraph.MostVariables)
        .Select(id => new GraphVariable(id, $"{id:00}a" + new string(letter, CausalGraph.LongestName - 3), true, 0.5, 0.5));
}
