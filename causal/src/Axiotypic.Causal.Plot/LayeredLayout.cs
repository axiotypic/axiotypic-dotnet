// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Typography;

namespace Axiotypic.Causal.Plot;

/// <summary>Finds the page size, places the variables and arrows, and draws them.</summary>
internal sealed class LayeredLayout
{
    private readonly DagLayout _layout;
    private readonly DiagramView _view;
    private readonly TextStyle _style;
    private readonly Dictionary<DagVariable, DiagramLabel> _labels;
    private readonly Dictionary<DagVariable, SizeD> _outlines;
    private readonly List<Dictionary<DagVariable, int>> _ranks;

    private LayeredLayout(DagLayout layout, DiagramLabels labels, DiagramView view, TextStyle style)
    {
        _layout = layout;
        _view = view;
        _style = style;
        var graph = layout.Graph;
        double em = style.Size;
        _labels = graph.Variables.ToDictionary(variable => variable, variable =>
            new DiagramLabel(labels.Names.GetValueOrDefault(variable, variable.Id), style, labels.MaximumWidth));
        // Give every line the same height, so that labels with as many lines have outlines of the same height.
        double line = _labels.Values.Select(label => label.LineHeight).DefaultIfEmpty().Max();
        _outlines = _labels.ToDictionary(label => label.Key, label =>
        {
            // Leave room for distinct arrowheads even on a short label with many parents.
            double ports = (Math.Max(graph.Parents(label.Key).Count, graph.Children(label.Key).Count) + 1) * 0.8 * em;
            double width = Math.Max(3 * em, label.Value.Width + 1.8 * em);
            double height = label.Value.Lines.Length * line + em;
            return layout.Direction == DiagramDirection.LeftToRight
                ? new SizeD(width, Math.Max(height, ports))
                : new SizeD(Math.Max(width, ports), height);
        });

        // Short arrows are easier to follow, but the pins or a small page can need every variable in its highest layer.
        var highest = LayerAssignment.Highest(graph);
        var shortest = LayerAssignment.Shorten(graph, highest);
        _ranks = shortest.All(rank => highest[rank.Key] == rank.Value) ? [highest] : [shortest, highest];
    }

    // Computing node edges and arrow lanes from centers can lose a few digits near a boundary.
    // Allow a trillionth of an em so the tolerance stays small compared with the gaps on any page.
    internal static double FitTolerance(double em) => 1e-12 * em;

    /// <summary>Draws the diagram on this page, or chooses a page if it is null.</summary>
    internal static DiagramLayout Draw(DagLayout layout, DiagramLabels labels, DiagramView view, SizeD? page, TextStyle style)
    {
        var drawing = new LayeredLayout(layout, labels, view, style);
        return drawing.Draw(page ?? drawing.SmallestPage());
    }

    private DiagramLayout Draw(SizeD page)
    {
        var plan = Fit(page, out string problem) ?? throw TooSmall(problem);
        plan.Arrange(_layout.Direction.Turn(page));
        var nodes = GetNodes(plan);
        (TextLine Line, double Center)? caption = null;
        if (_view.Caption is { } text)
        {
            var (height, center) = plan.CaptionSpace(page.Height, _layout.Direction, _view);
            var line = DiagramDrawing.SetCaption(text, _style, page.Width, height)
                ?? throw TooSmall("The page has too little room for the caption.");
            caption = (line, center);
        }

        // Route the full graph so hidden arrows still reserve their ports and lanes.
        var arrows = ArrowRouting.Route(_layout.Graph, _view.Path, plan, _layout.Direction, _style.Size);
        ImmutableArray<DiagramArrow> hidden = [];
        if (!_view.Hidden.IsEmpty)
        {
            bool IsHidden(DiagramArrow arrow) => _view.Hidden.Contains((arrow.From, arrow.To));
            hidden = [.. arrows.Where(IsHidden)];
            arrows = arrows.RemoveAll(IsHidden);
        }

        var picture = DiagramDrawing.Draw(page, nodes, _labels, arrows, _layout.Direction, _style, caption);
        var summary = DiagramText.Describe(_layout.Graph, nodes, arrows, hidden, _view);
        return new(picture, nodes, arrows, hidden, _view.Caption, summary);
    }

    // Uses the layers with the shortest arrows if they fit. Gives null and the reason if no layers fit the page.
    private LayerPlan? Fit(SizeD page, out string problem)
    {
        problem = "";
        foreach (var plan in FindPlans())
        {
            if (plan.Fit(_layout.Direction.Turn(page)) is not { } reason)
            {
                return plan;
            }

            problem = reason;
        }

        return null;
    }

    // Gives a plan for each choice of layers that the pins allow.
    private LayerPlan[] FindPlans()
    {
        LayerPlan[] plans = [.. _ranks.Select(ranks => new LayerPlan(_layout, ranks,
            _outlines.ToDictionary(outline => outline.Key, outline => _layout.Direction.Turn(outline.Value)), _style.Size))];
        LayerPlan[] possible = [.. plans.Where(plan => plan.FindConflict() is null)];
        return possible.Length > 0 ? possible : throw new InvalidOperationException(plans[^1].FindConflict());
    }

    private ImmutableArray<DiagramNode> GetNodes(LayerPlan plan) => [.. _layout.Graph.Variables.Select(variable =>
        new DiagramNode(variable, _labels[variable].Text, _layout.Direction.Turn(plan.Center(variable)), _outlines[variable], _view))];

    private InvalidOperationException TooSmall(string problem)
    {
        var page = SmallestPage();
        return new(FormattableString.Invariant($"{problem} A page {page.Width} units wide and {page.Height} units high works."));
    }

    // Finds a page with whole dimensions, starting with the smallest plan the search found.
    private SizeD SmallestPage()
    {
        // The layers can differ in both width and height. Take the page with the smaller area, then the shorter arrows.
        var page = FindPlans().Select(plan => _layout.Direction.Turn(plan.SmallestPage()))
            .Select(least => new SizeD(Math.Ceiling(least.Width), Math.Ceiling(least.Height)))
            .MinBy(size => size.Width * size.Height);
        if (_view.Caption is null)
        {
            return page;
        }

        // Make room for the caption at its normal size. The nodes spread out over a taller page, so the space beside them
        // grows more slowly than the page. Use how fast it grew to choose the next height.
        var caption = DiagramDrawing.MeasureCaption(_view.Caption, _style);
        page = new(Math.Max(page.Width, Math.Ceiling(caption.Width)), page.Height);
        double missing = Missing();
        double step = missing;
        while (missing > 0)
        {
            double before = page.Height;
            // At large pin coordinates a caption can be smaller than the distance between representable heights.
            double height = Math.Ceiling(before + Math.Max(1, step));
            if (height <= before || !double.IsFinite(height))
            {
                throw new InvalidOperationException("The page is too tall to place the caption at this scale.");
            }

            page = new(page.Width, height);
            double left = Missing();
            double rate = (missing - left) / (page.Height - before);
            step = rate > 0 ? Math.Min(left / rate, page.Height) : 2 * (page.Height - before);
            missing = left;
        }

        return page;

        double Missing()
        {
            var plan = Fit(page, out _)!;
            // From top to bottom, the space depends only on the layers. Finding an order takes far longer.
            if (_layout.Direction == DiagramDirection.LeftToRight)
            {
                plan.Arrange(_layout.Direction.Turn(page));
            }

            return caption.Height - plan.CaptionSpace(page.Height, _layout.Direction, _view).Height;
        }
    }
}
