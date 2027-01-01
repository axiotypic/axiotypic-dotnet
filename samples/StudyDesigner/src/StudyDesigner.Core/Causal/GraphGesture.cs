// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace StudyDesigner.Core.Causal;

/// <summary>
/// A pointer that is down on the graph: it moves a variable, draws a new arrow, or gives an arrow another end. Each method takes the
/// drawing from before the gesture.
/// </summary>
/// <param name="Grip">What the pointer took hold of.</param>
/// <param name="Start">Where it went down.</param>
/// <param name="Now">Where it is.</param>
/// <param name="HasMoved">Whether it went far enough to be more than a click.</param>
public sealed record GraphGesture(GraphGrip Grip, PointD Start, PointD Now, bool HasMoved = false)
{
    /// <summary>The effect of a new arrow, in standard deviations. A person can change it.</summary>
    public const double NewEffect = 0.2;

    private const double ClickReach = 4;

    /// <summary>Starts a gesture.</summary>
    /// <param name="grip">What is under the pointer.</param>
    /// <param name="x">The distance from the left.</param>
    /// <param name="y">The distance from the top.</param>
    public GraphGesture(GraphGrip grip, double x, double y) : this(grip, new PointD(x, y), new PointD(x, y))
    {
    }

    /// <summary>What a press selects.</summary>
    /// <param name="grip">What is under the pointer, or null.</param>
    public static GraphSelection Select(GraphGrip? grip) => grip switch
    {
        null => GraphSelection.None,
        { Kind: GripKind.Variable or GripKind.Edge } => GraphSelection.Variable(grip.From),
        _ => GraphSelection.Arrow(grip.From, grip.To),
    };

    /// <summary>The gesture with the pointer at another place.</summary>
    /// <param name="x">The distance from the left.</param>
    /// <param name="y">The distance from the top.</param>
    public GraphGesture MoveTo(double x, double y) =>
        this with { Now = new(x, y), HasMoved = HasMoved || double.Hypot(x - Start.X, y - Start.Y) > ClickReach };

    /// <summary>The graph with the variable where the pointer has it. It is the same graph if the pointer holds something else.</summary>
    /// <param name="drawing">The drawing from before the gesture.</param>
    /// <param name="inputs">The inputs.</param>
    public CausalInputs Preview(GraphDrawing drawing, CausalInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(inputs);
        if (!HasMoved || Grip.Kind != GripKind.Variable || inputs.Graph.Find(Grip.From) is null
            || drawing.Variables.FirstOrDefault(drawn => drawn.Variable.Id == Grip.From) is not { } drawn)
        {
            return inputs;
        }

        var (x, y) = drawing.ToGraph(drawn.X + Now.X - Start.X, drawn.Y + Now.Y - Start.Y);
        return inputs.WithGraph(inputs.Graph.Move(Grip.From, x, y));
    }

    /// <summary>
    /// The variables that the arrow in the pointer would join. One of the two is null while the pointer is not over a variable. The
    /// result is null if the pointer has no arrow, or if the variable at the other end is gone. Ctrl+Z can remove it during the
    /// gesture.
    /// </summary>
    /// <param name="drawing">The drawing from before the gesture.</param>
    public GraphSelection? GetArrow(GraphDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        if (!HasMoved || Grip.Kind is GripKind.Variable or GripKind.Arrow)
        {
            return null;
        }

        var fixedEnd = Grip.Kind == GripKind.ArrowStart ? Grip.To : Grip.From;
        if (drawing.Variables.All(drawn => drawn.Variable.Id != fixedEnd))
        {
            return null;
        }

        var target = drawing.Find(Now.X, Now.Y)?.Id;
        return Grip.Kind == GripKind.ArrowStart
            ? GraphSelection.NewArrow(target == Grip.To ? null : target, Grip.To)
            : GraphSelection.NewArrow(Grip.From, target == Grip.From ? null : target);
    }

    /// <summary>
    /// What the gesture does when the pointer goes up. An arrow that the graph cannot have changes nothing. It is selected, so that
    /// the page can say what is wrong with it.
    /// </summary>
    /// <param name="drawing">The drawing from before the gesture.</param>
    /// <param name="inputs">The inputs.</param>
    public (CausalInputs Inputs, GraphSelection Selection) Finish(GraphDrawing drawing, CausalInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var graph = inputs.Graph;

        // The graph can have changed since the pointer went down, for example with Ctrl+Z.
        var old = Grip.Kind == GripKind.Edge ? null : graph.Find(Grip.From, Grip.To);
        if (GetArrow(drawing)?.In(graph) is not { From: { } from, To: { } to } wanted || (Grip.Kind != GripKind.Edge && old is null))
        {
            return (Preview(drawing, inputs), Select(Grip).In(graph));
        }

        if ((old is null ? graph.GetArrowProblem(from, to) : graph.GetReconnectProblem(old, from, to)) is not null)
        {
            return (inputs, wanted);
        }

        return (old is null ? inputs.WithGraph(graph.Add(from, to, NewEffect))
            : (old.From, old.To) == (from, to) ? inputs
            : inputs.WithGraph(graph.Reconnect(old, from, to)), GraphSelection.Arrow(from, to));
    }
}
