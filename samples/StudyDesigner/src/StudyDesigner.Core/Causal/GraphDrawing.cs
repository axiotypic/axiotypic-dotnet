// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace StudyDesigner.Core.Causal;

/// <summary>
/// Where everything in the graph is, in units of the screen. Each app draws it with its own controls, so that a person can select
/// a variable, move it and hear its name.
/// </summary>
public sealed record GraphDrawing
{
    /// <summary>The width of the box of a variable.</summary>
    public const double BoxWidth = 132;

    /// <summary>The height of the box of a variable.</summary>
    public const double BoxHeight = 48;

    /// <summary>The narrowest drawing that has space for three boxes side by side.</summary>
    public const double SmallestWidth = 480;

    /// <summary>The part of the width that keeps two boxes side by side apart, even in the narrowest drawing.</summary>
    internal const double SmallestStep = (BoxWidth + 12) / (SmallestWidth - BoxWidth - (2 * Margin));

    private const double Margin = 18;
    private const double Gap = 3;
    private const double LabelHeight = 20;

    // The share of an arrow that its own effect can cover.
    private const double MostHidden = 0.7;

    // From one line of boxes to the next. An arrow between them then has space for its effect beside it.
    private const double LineStep = BoxHeight + LabelHeight + 4;
    private const double Reach = 7;
    private const double ShortestArrow = 5;

    // The places for an effect along its arrow. The middle is best.
    private static readonly double[] s_labelPlaces = [0.5, 0.42, 0.58, 0.34, 0.66, 0.26, 0.74];

    /// <summary>The width of the drawing.</summary>
    public required double Width { get; init; }

    /// <summary>The height of the drawing.</summary>
    public required double Height { get; init; }

    /// <summary>The variables.</summary>
    public required ImmutableArray<DrawnVariable> Variables { get; init; }

    /// <summary>The arrows. The ones that matter most come last, so that they are on top.</summary>
    public required ImmutableArray<DrawnArrow> Arrows { get; init; }

    /// <summary>
    /// The arrows that show their effect, in an order that does not depend on the results. Each effect is also a button, and a button
    /// that changes its place among the others loses the keyboard.
    /// </summary>
    public IEnumerable<DrawnArrow> Labeled =>
        Arrows.Where(arrow => arrow.Label.Length > 0).OrderBy(arrow => (arrow.From, arrow.To));

    /// <summary>What the colors stand for.</summary>
    public required ImmutableArray<(ArrowKind Kind, string Text)> Legend { get; init; }

    /// <summary>The height that a graph needs. It does not change while a person moves a variable or removes a part.</summary>
    /// <param name="graph">The graph.</param>
    public static double GetHeight(CausalGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return BoxHeight + (2 * Margin) + (LineStep * (graph.Lines - 1));
    }

    /// <summary>Places the graph.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="analysis">The results, or null if there are none. They can be a moment older than the inputs.</param>
    /// <param name="width">The width of the drawing.</param>
    /// <param name="added">An arrow that a person is about to add, or null.</param>
    public static GraphDrawing Create(CausalInputs inputs, CausalAnalysis? analysis, double width, (int From, int To)? added = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var graph = inputs.Graph;
        var height = GetHeight(graph);
        width = double.Max(width, SmallestWidth);
        var variables = graph.Variables.Select(variable => new DrawnVariable(variable,
            Place(variable.X, width, BoxWidth), Place(variable.Y, height, BoxHeight),
            GetRole(inputs, variable), inputs.Adjusted.Contains(variable.Id))).ToImmutableArray();
        var places = variables.ToDictionary(drawn => drawn.Variable.Id, drawn => new PointD(drawn.X, drawn.Y));

        var loop = added is { } problem ? graph.GetArrowProblem(problem.From, problem.To)?.Loop ?? [] : [];
        var arrows = new List<DrawnArrow>();
        foreach (var arrow in graph.Arrows.OrderBy(arrow => GetKind(arrow.From, arrow.To)))
        {
            if (Draw(arrow.From, arrow.To, GetKind(arrow.From, arrow.To), isNew: false) is { } drawn)
            {
                arrows.Add(drawn with { Label = GraphText.Effect(arrow.Effect) });
            }
        }

        var canvas = new RectD(0, 0, width, height);
        var labels = PlaceLabels(arrows, canvas, places.Values);
        for (var i = 0; i < arrows.Count; i++)
        {
            arrows[i] = arrows[i] with { LabelBounds = labels[i] };
        }

        if (added is { } wanted && wanted.From != wanted.To && graph.Find(wanted.From, wanted.To) is null
            && Draw(wanted.From, wanted.To, loop.IsEmpty ? ArrowKind.Other : ArrowKind.Loop, isNew: true) is { } newArrow)
        {
            arrows.Add(loop.IsEmpty
                ? newArrow
                : newArrow with { Label = "Loop", LabelBounds = PlaceLabel(newArrow, "Loop", canvas, places.Values, labels) });
        }

        return new()
        {
            Width = width,
            Height = height,
            Variables = variables,
            Arrows = [.. arrows],
            Legend = GetLegend(analysis, [.. arrows.Select(arrow => arrow.Kind)]),
        };

        ArrowKind GetKind(int from, int to) => loop.IsEmpty ? analysis?.GetKind(from, to) ?? ArrowKind.Other
            : loop.Contains((from, to)) ? ArrowKind.Loop
            : ArrowKind.Other;

        DrawnArrow? Draw(int from, int to, ArrowKind kind, bool isNew) => DrawArrow(places[from], places[to], kind) is { } line
            ? new(from, to, kind, isNew, line.Start, line.End, line.Head, line.Width, "", default)
            : null;
    }

    /// <summary>The place in the graph of a point in the drawing.</summary>
    /// <param name="x">The distance from the left.</param>
    /// <param name="y">The distance from the top.</param>
    public (double X, double Y) ToGraph(double x, double y) => (Share(x, Width, BoxWidth), Share(y, Height, BoxHeight));

    /// <summary>The variable whose box is at a point, or null.</summary>
    /// <param name="x">The distance from the left.</param>
    /// <param name="y">The distance from the top.</param>
    public GraphVariable? Find(double x, double y) => Variables.LastOrDefault(drawn =>
        double.Abs(x - drawn.X) <= BoxWidth / 2 && double.Abs(y - drawn.Y) <= BoxHeight / 2)?.Variable;

    /// <summary>What a person takes hold of at a point, or null.</summary>
    /// <param name="x">The distance from the left.</param>
    /// <param name="y">The distance from the top.</param>
    /// <param name="selection">What is selected. Only the selected arrow has ends to take hold of.</param>
    public GraphGrip? GetGrip(double x, double y, GraphSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.Part == GraphPart.Arrow
            && Arrows.FirstOrDefault(arrow => arrow.From == selection.From && arrow.To == selection.To) is { } selected)
        {
            // Both ends of a short arrow can be in reach.
            var toEnd = double.Hypot(x - selected.Head[0].X, y - selected.Head[0].Y);
            var toStart = double.Hypot(x - selected.Start.X, y - selected.Start.Y);
            if (double.Min(toEnd, toStart) <= Reach)
            {
                return new(toEnd <= toStart ? GripKind.ArrowEnd : GripKind.ArrowStart, selected.From, selected.To);
            }
        }

        // The distance to the outline of the box is negative inside.
        foreach (var drawn in Variables.Reverse())
        {
            var outside = double.Max(double.Abs(x - drawn.X) - (BoxWidth / 2), double.Abs(y - drawn.Y) - (BoxHeight / 2));
            if (outside <= Reach)
            {
                return new(outside >= -Reach ? GripKind.Edge : GripKind.Variable, drawn.Variable.Id, drawn.Variable.Id);
            }
        }

        return Arrows.LastOrDefault(arrow => !arrow.IsNew && (IsInside(arrow.LabelBounds, x, y) || GetDistance(arrow, x, y) <= Reach))
            is { } hit ? new(GripKind.Arrow, hit.From, hit.To) : null;
    }

    private static bool IsInside(RectD bounds, double x, double y) =>
        x >= bounds.X && x <= bounds.X + bounds.Width && y >= bounds.Y && y <= bounds.Y + bounds.Height;

    private static double GetDistance(DrawnArrow arrow, double x, double y)
    {
        var (dx, dy) = (arrow.End.X - arrow.Start.X, arrow.End.Y - arrow.Start.Y);
        var share = double.Clamp((((x - arrow.Start.X) * dx) + ((y - arrow.Start.Y) * dy)) / ((dx * dx) + (dy * dy)), 0, 1);
        return double.Hypot(x - arrow.Start.X - (share * dx), y - arrow.Start.Y - (share * dy));
    }

    private static double Place(double share, double length, double box) =>
        Margin + (box / 2) + (share * (length - box - (2 * Margin)));

    private static double Share(double place, double length, double box) =>
        double.Clamp((place - Margin - (box / 2)) / (length - box - (2 * Margin)), 0, 1);

    private static string GetRole(CausalInputs inputs, GraphVariable variable) => variable switch
    {
        { IsMeasured: false } => "Not measured",
        { Id: var id } when id == inputs.Cause => "Cause",
        { Id: var id } when id == inputs.Outcome => "Outcome",
        { Id: var id } when inputs.Adjusted.Contains(id) => "Adjusted for",
        _ => "",
    };

    // The line runs between the middles of two boxes and stops at their edges. In a narrow gap it has a smaller head. There is no
    // arrow between boxes that touch.
    private static (PointD Start, PointD End, ImmutableArray<PointD> Head, double Width)? DrawArrow(
        PointD from, PointD to, ArrowKind kind)
    {
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        var length = double.Hypot(dx, dy);
        var cut = double.Min(((BoxWidth / 2) + Gap) / double.Abs(dx), ((BoxHeight / 2) + Gap) / double.Abs(dy));
        var (width, headLength, headWidth) = kind == ArrowKind.Other ? (1.5, 10.0, 4.5) : (3.0, 13.0, 6.5);
        var space = length * (1 - (2 * cut));
        if (!(space > ShortestArrow))
        {
            return null;
        }

        if (space <= headLength)
        {
            (headLength, headWidth) = (0.75 * space, 0.75 * space * headWidth / headLength);
        }

        var (ux, uy) = (dx / length, dy / length);
        var tip = new PointD(to.X - (cut * dx), to.Y - (cut * dy));
        var back = new PointD(tip.X - (headLength * ux), tip.Y - (headLength * uy));
        return (new(from.X + (cut * dx), from.Y + (cut * dy)), new(back.X + ux, back.Y + uy),
        [
            tip,
            new(back.X - (headWidth * uy), back.Y + (headWidth * ux)),
            new(back.X + (headWidth * uy), back.Y - (headWidth * ux)),
        ], width);
    }

    // The arrows that matter most are the last ones, and their effects get the best places. If the other effects then have no free
    // place, the other order can work.
    private static RectD[] PlaceLabels(List<DrawnArrow> arrows, RectD canvas, IReadOnlyCollection<PointD> boxes)
    {
        int[] order = [.. Enumerable.Range(0, arrows.Count)];
        return new[] { order.Reverse(), order }.Select(indices =>
        {
            var (labels, placed, overlap) = (new RectD[arrows.Count], new List<RectD>(), 0.0);
            foreach (var i in indices)
            {
                labels[i] = PlaceLabel(arrows[i], arrows[i].Label, canvas, boxes, placed);
                overlap += GetOverlap(labels[i], canvas, boxes, placed);
                placed.Add(labels[i]);
            }

            return (Labels: labels, Overlap: overlap);
        }).MinBy(result => result.Overlap).Labels;
    }

    // The effect goes to the first place along the arrow where it is inside the drawing and covers no box and no other effect. A
    // short arrow may have no such place, or the effect would hide it. Then the effect goes beside it. In a crowded graph that can
    // fail too, and the effect goes where it covers least.
    private static RectD PlaceLabel(
        DrawnArrow arrow, string text, RectD canvas, IReadOnlyCollection<PointD> boxes, IReadOnlyCollection<RectD> labels)
    {
        var width = 14 + (7 * text.Length);

        // The line stops inside the head. The whole arrow goes on to the tip, and its middle is the middle of the gap.
        var (dx, dy) = (arrow.Head[0].X - arrow.Start.X, arrow.Head[0].Y - arrow.Start.Y);
        var length = double.Hypot(dx, dy);
        var (acrossX, acrossY) = (-dy / length, dx / length);
        var beside = (double.Abs(acrossX) * width / 2) + (double.Abs(acrossY) * LabelHeight / 2) + arrow.Width;
        var hidden = double.Min(width / double.Abs(dx), LabelHeight / double.Abs(dy));
        double[] offsets = hidden > MostHidden ? [beside, -beside] : [0, beside, -beside];
        var candidates = offsets.SelectMany(offset => s_labelPlaces.Select(share => At(share, offset, 0))).ToList();
        if (length < width && double.Abs(dy) < double.Abs(dx))
        {
            // The gap between two boxes side by side is too narrow for the effect, so it can also go above or below them. If a
            // third box is there, it can go a little to one side.
            var outside = ((BoxHeight + LabelHeight) / 2) + 3 + (double.Abs(dy / dx) * BoxWidth / 2);
            double[] sides = [0, -width / 2.0, width / 2.0, -width, width];
            candidates.AddRange(sides.SelectMany(aside => new[] { At(0.5, -outside, aside), At(0.5, outside, aside) }));
        }

        return candidates.MinBy(label => GetOverlap(label, canvas, boxes, labels));

        RectD At(double share, double offset, double aside) => new(
            arrow.Start.X + (share * dx) + (offset * acrossX) + aside - (width / 2.0),
            arrow.Start.Y + (share * dy) + (offset * acrossY) - (LabelHeight / 2), width, LabelHeight);
    }

    // The area of an effect that covers something or is outside the drawing. Outside counts half, because a person can still select
    // the effect there. Over a box, the press can go to the box.
    private static double GetOverlap(
        RectD label, RectD canvas, IReadOnlyCollection<PointD> boxes, IReadOnlyCollection<RectD> labels) =>
        (GetOutside(label, canvas) / 2)
        + boxes.Select(box => new RectD(box.X - (BoxWidth / 2), box.Y - (BoxHeight / 2), BoxWidth, BoxHeight)).Concat(labels)
            .Sum(other => GetOverlap(label, other));

    // It is exactly zero inside, so that a rounding error does not choose the place.
    private static double GetOutside(RectD label, RectD canvas)
    {
        var width = double.Max(canvas.X - label.X, 0) + double.Max(label.Right - canvas.Right, 0);
        var height = double.Max(canvas.Y - label.Y, 0) + double.Max(label.Bottom - canvas.Bottom, 0);
        return (width * label.Height) + (height * label.Width);
    }

    // The area that two rectangles share, with a small space around them.
    private static double GetOverlap(RectD first, RectD second)
    {
        const double Space = 2;
        var width = double.Min(first.Right, second.Right) - double.Max(first.X, second.X) + Space;
        var height = double.Min(first.Bottom, second.Bottom) - double.Max(first.Y, second.Y) + Space;
        return width > 0 && height > 0 ? width * height : 0;
    }

    private static ImmutableArray<(ArrowKind Kind, string Text)> GetLegend(CausalAnalysis? analysis, ImmutableArray<ArrowKind> kinds)
    {
        var bias = analysis?.MainFault?.Kind == ChoiceFaultKind.Mediator ? "Part of the effect that the analysis removes" : "Open path that adds bias";
        return
        [
            .. new (ArrowKind Kind, string Text)[]
            {
                (ArrowKind.Effect, "The effect you asked about"),
                (ArrowKind.Bias, bias),
                (ArrowKind.Loop, "Arrows in the loop"),
                (ArrowKind.Other, "Other effects"),
            }.Where(entry => kinds.Contains(entry.Kind)),
        ];
    }
}
