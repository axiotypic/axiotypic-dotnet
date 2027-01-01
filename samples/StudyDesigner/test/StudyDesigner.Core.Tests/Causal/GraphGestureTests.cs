// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

public class GraphGestureTests
{
    private static readonly GraphDrawing s_drawing = GraphDrawing.Create(Tutored, null, 756);

    [Fact]
    public void Click_SelectsWithoutAChange()
    {
        var (x, y) = GetPlace(Grade);
        var (inputs, selection) = Press(x, y, GraphSelection.None).MoveTo(x + 3, y + 2).Finish(s_drawing, Tutored);

        Assert.Same(Tutored, inputs);
        Assert.Equal(GraphSelection.Variable(Grade), selection);
        Assert.Equal(GraphSelection.None, GraphGesture.Select(s_drawing.GetGrip(5, 5, GraphSelection.None)));
    }

    [Fact]
    public void Drag_MovesAVariable_AsFarAsThePointer()
    {
        // The pointer takes the box 20 to the right of its middle, and that stays so.
        var (x, y) = GetPlace(Practice);
        var gesture = Press(x + 20, y, GraphSelection.None).MoveTo(x + 120, y + 30);
        var (inputs, selection) = gesture.Finish(s_drawing, Tutored);
        var moved = GraphDrawing.Create(inputs, null, 756).Variables.Single(drawn => drawn.Variable.Id == Practice);

        Assert.Equal((x + 100, y + 30), (moved.X, moved.Y));
        Assert.Equal(GraphSelection.Variable(Practice), selection);
        Assert.Null(gesture.GetArrow(s_drawing));
        Assert.Equal(inputs.Graph.Variables, gesture.Preview(s_drawing, Tutored).Graph.Variables);
    }

    [Fact]
    public void Drag_FromAnEdge_AddsAnArrow()
    {
        var gesture = Press(Edge(Grade), GetPlace(Practice));
        var (inputs, selection) = gesture.Finish(s_drawing, Tutored);

        Assert.Equal(GraphSelection.NewArrow(Grade, Practice), gesture.GetArrow(s_drawing));
        Assert.Equal(new(Grade, Practice, GraphGesture.NewEffect), inputs.Graph.Find(Grade, Practice));
        Assert.Equal(GraphSelection.Arrow(Grade, Practice), selection);
    }

    [Fact]
    public void Drag_ToNowhere_AddsNothing()
    {
        var gesture = Press(Edge(Grade), (5, 5));

        Assert.Equal(GraphSelection.NewArrow(Grade, null), gesture.GetArrow(s_drawing));
        Assert.Same(Tutored, gesture.Finish(s_drawing, Tutored).Inputs);
        Assert.Same(Tutored, Press(Edge(Grade), GetPlace(Grade)).Finish(s_drawing, Tutored).Inputs);
    }

    [Theory]
    [InlineData(Practice, Grade)]
    [InlineData(Grade, Tutoring)]
    public void Drag_ThatMakesNoValidArrow_ShowsTheProblem(int from, int to)
    {
        var (inputs, selection) = Press(Edge(from), GetPlace(to)).Finish(s_drawing, Tutored);

        Assert.Same(Tutored, inputs);
        Assert.Equal(GraphSelection.NewArrow(from, to), selection);
        Assert.NotNull(inputs.Graph.GetArrowProblem(from, to));
    }

    [Fact]
    public void Drag_OfAnEnd_GivesTheArrowAnotherVariable()
    {
        var arrow = s_drawing.Arrows.Single(drawn => (drawn.From, drawn.To) == (Distance, Tutoring));
        var selected = GraphSelection.Arrow(Distance, Tutoring);
        var end = Press(arrow.Head[0].X, arrow.Head[0].Y, selected).MoveTo(GetPlace(Score).X, GetPlace(Score).Y);
        var start = Press(arrow.Start.X, arrow.Start.Y, selected).MoveTo(GetPlace(ExamVersion).X, GetPlace(ExamVersion).Y);

        var (inputs, selection) = end.Finish(s_drawing, Tutored);
        Assert.Null(inputs.Graph.Find(Distance, Tutoring));
        Assert.Equal(-0.4, inputs.Graph.Find(Distance, Score)!.Effect);
        Assert.Equal(GraphSelection.Arrow(Distance, Score), selection);
        Assert.Equal(-0.4, start.Finish(s_drawing, Tutored).Inputs.Graph.Find(ExamVersion, Tutoring)!.Effect);

        // Back where it was, it changes nothing.
        var back = end.MoveTo(GetPlace(Tutoring).X, GetPlace(Tutoring).Y).Finish(s_drawing, Tutored);
        Assert.Same(Tutored, back.Inputs);
        Assert.Equal(selected, back.Selection);

    }

    // Undo from the keyboard can remove a variable while a pointer holds it.
    [Fact]
    public void Gesture_SurvivesTheLossOfItsVariable()
    {
        var smaller = Tutored.WithGraph(Tutored.Graph.Remove(Practice));
        var (inputs, selection) = Press(GetPlace(Practice), (5, 5)).Finish(s_drawing, smaller);

        Assert.Same(smaller, inputs);
        Assert.Equal(GraphSelection.None, selection);
        Assert.Same(smaller, Press(Edge(Practice), GetPlace(Reply)).Finish(s_drawing, smaller).Inputs);
        Assert.Same(smaller, Press(Edge(Grade), GetPlace(Practice)).Finish(s_drawing, smaller).Inputs);

        // The graph is drawn again while the pointer is still down. Nothing can show an arrow from a variable that is gone.
        var after = GraphDrawing.Create(smaller, null, 800);
        Assert.Null(Press(Edge(Practice), GetPlace(Reply)).GetArrow(after));
        Assert.Null(new GraphGesture(new(GripKind.ArrowStart, Tutoring, Practice), 0, 0).MoveTo(50, 50).GetArrow(after));
        Assert.Null(new GraphGesture(new(GripKind.ArrowEnd, Practice, Score), 0, 0).MoveTo(50, 50).GetArrow(after));
        Assert.Equal(GraphSelection.NewArrow(Tutoring, null),
            new GraphGesture(new(GripKind.ArrowEnd, Tutoring, Practice), 0, 0).MoveTo(5, 5).GetArrow(after));
    }

    private static GraphGesture Press(double x, double y, GraphSelection selection) =>
        new(s_drawing.GetGrip(x, y, selection)!, x, y);

    private static GraphGesture Press((double X, double Y) start, (double X, double Y) end) =>
        Press(start.X, start.Y, GraphSelection.None).MoveTo(end.X, end.Y);

    private static (double X, double Y) Edge(int id) => (GetPlace(id).X + 66, GetPlace(id).Y);

    private static (double X, double Y) GetPlace(int id) =>
        s_drawing.Variables.Where(drawn => drawn.Variable.Id == id).Select(drawn => (drawn.X, drawn.Y)).Single();
}
