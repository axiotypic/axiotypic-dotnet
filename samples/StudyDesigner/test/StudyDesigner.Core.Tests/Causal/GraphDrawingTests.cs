// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using static StudyDesigner.Core.Causal.CausalExamples;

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
            var boxes = drawing.Variables.Select(drawn => new RectD(drawn.X - 66, drawn.Y - 24, 132, 48))
                .Concat(drawing.Arrows.Select(arrow => arrow.LabelBounds)).ToList();
            for (var i = 0; i < boxes.Count; i++)
            {
                for (var j = int.Max(i + 1, drawing.Variables.Length); j < boxes.Count; j++)
                {
                    Assert.False(boxes[i].X < boxes[j].Right && boxes[j].X < boxes[i].Right && boxes[i].Y < boxes[j].Bottom
                        && boxes[j].Y < boxes[i].Bottom, $"{boxes[i]} covers {boxes[j]} at width {width}.");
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

    private static (double X, double Y) Place(GraphDrawing drawing, int id) =>
        drawing.Variables.Where(drawn => drawn.Variable.Id == id).Select(drawn => (drawn.X, drawn.Y)).Single();
}
