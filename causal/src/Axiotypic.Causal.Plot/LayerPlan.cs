// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>The positions of the variables, and of the skipping arrows in each layer that they pass through.</summary>
/// <remarks>
/// A plan always runs from top to bottom. For a diagram that runs from left to right, it swaps horizontal and vertical in
/// the pins. The caller does the same with the sizes that it passes and the positions that it reads.
/// </remarks>
internal sealed class LayerPlan
{
    // A gap between two layers holds a bend, a slanted line, another bend and an arrowhead.
    private const double LayerGap = 1.6;

    private readonly Dictionary<DagVariable, int> _ranks;
    private readonly Dictionary<DagVariable, LayerItem> _variables = [];
    private readonly Dictionary<(DagVariable From, DagVariable To), LayerItem[]> _steps = [];
    private readonly Layer[] _layers;
    private readonly double _em;

    internal LayerPlan(DagLayout layout, Dictionary<DagVariable, int> ranks, Dictionary<DagVariable, SizeD> sizes, double em)
    {
        var graph = layout.Graph;
        _ranks = ranks;
        _em = em;
        _layers = [.. Enumerable.Range(0, ranks.Values.DefaultIfEmpty(-1).Max() + 1).Select(_ => new Layer())];
        foreach (var variable in graph.Variables)
        {
            PointD? pin = layout.Pins.TryGetValue(variable, out var center) ? layout.Direction.Turn(center) : null;
            var item = new LayerItem(_variables.Count, variable, sizes[variable], pin);
            _variables.Add(variable, item);
            _layers[ranks[variable]].Items.Add(item);
        }

        foreach (var from in graph.Variables)
        {
            foreach (var to in graph.Children(from))
            {
                LayerItem[] steps = [.. Enumerable.Range(0, ranks[to] - ranks[from] - 1)
                    .Select(_ => new LayerItem(_variables[from].Declaration, null, default, null))];
                _steps.Add((from, to), steps);
                var previous = _variables[from];
                double? start = _variables[from].Pin?.X ?? _variables[to].Pin?.X;
                double? end = _variables[to].Pin?.X ?? start;
                for (int i = 0; i <= steps.Length; i++)
                {
                    var next = i < steps.Length ? steps[i] : _variables[to];
                    if (i < steps.Length)
                    {
                        next.Target = start + (end - start) * (i + 1) / (steps.Length + 1);
                        _layers[ranks[from] + 1 + i].Items.Add(next);
                    }

                    previous.Below.Add(next);
                    next.Above.Add(previous);
                    previous = next;
                }
            }
        }
    }

    /// <summary>Finds why the pins do not work with these layers on a page of any size, or null if they do.</summary>
    internal string? FindConflict()
    {
        double tolerance = LayeredLayout.FitTolerance(_em);
        foreach (var layer in _layers)
        {
            double right = double.NegativeInfinity;
            foreach (var item in layer.Pinned)
            {
                string id = DiagramText.Escape(item.Variable!.Id);
                if (item.Left < _em / 4 - tolerance)
                {
                    return $"The page cannot contain the pinned node '{id}'.";
                }

                if (item.Left < right + _em / 8 - tolerance)
                {
                    return $"Pinned nodes overlap in the layer at '{id}'.";
                }

                right = item.Right;
            }
        }

        return SpreadLayers(null) is null ? "Pinned layers overlap or leave too little room between them or before the first one." : null;
    }

    /// <summary>Gives the smallest page found for these layers. The pins must have no conflict.</summary>
    internal SizeD SmallestPage() => new(
        _layers.Select(layer => layer.LeastWidth(_em)).DefaultIfEmpty(_em / 2).Max(),
        Math.Max(_em / 2, SpreadLayers(null)!.Value));

    /// <summary>Spaces the layers over the page. Gives the reason if it is too small. The pins must have no conflict.</summary>
    internal string? Fit(SizeD page)
    {
        double tolerance = LayeredLayout.FitTolerance(_em);
        if (page.Height < FitLimit(SpreadLayers(page.Height)!.Value))
        {
            return "The page has too little room for all layers and their arrows.";
        }

        foreach (var layer in _layers)
        {
            if (layer.Pinned.LastOrDefault() is { } last && last.Right > page.Width - _em / 4 + tolerance)
            {
                return $"The page cannot contain the pinned node '{DiagramText.Escape(last.Variable!.Id)}'.";
            }

            if (page.Width < layer.LeastWidth(_em) - tolerance)
            {
                return layer.Items.Find(item => item.Variable is not null) is { Variable: { } variable }
                    ? $"The page has too little room for '{DiagramText.Escape(variable.Id)}' and its neighbors."
                    : "The page has too little room for the arrows that skip a layer.";
            }
        }

        return null;
    }

    /// <summary>Orders and places the items in each layer. The layers must fit the page.</summary>
    internal void Arrange(SizeD page)
    {
        LayerOrder.Reduce(_layers, LongArrows(), page.Width, _em);
        LayerPlacement.Place(_layers, page.Width, _em);
        foreach (var ((from, _), steps) in _steps)
        {
            LayerPlacement.Straighten(steps, _layers, _ranks[from] + 1, page.Width, _em);
        }
    }

    internal PointD Center(DagVariable variable) =>
        _variables[variable] is var item && item.Pin is { } pin ? pin : new(item.X, LayerOf(variable).Middle);

    /// <summary>Gives the outline of a variable.</summary>
    internal RectD Outline(DagVariable variable)
    {
        var (center, item) = (Center(variable), _variables[variable]);
        return new(center.X - item.Width / 2, center.Y - item.Height / 2, item.Width, item.Height);
    }

    internal Layer LayerOf(DagVariable variable) => _layers[_ranks[variable]];

    /// <summary>Gives the larger space above or below the visible graph and its center on the page.</summary>
    internal (double Height, double Center) CaptionSpace(double pageHeight, DiagramDirection direction, DiagramView view)
    {
        // A view with a caption has a treatment, so the graph has at least one layer.
        double top = _layers[0].Top;
        double bottom = _layers[^1].Bottom;
        if (direction == DiagramDirection.LeftToRight)
        {
            // An arrow that skips a column can run above or below every node.
            top = _variables.Values.Min(item => item.Left);
            bottom = _variables.Values.Max(item => item.Right);
            foreach (var (arrow, steps) in _steps)
            {
                if (steps.Length == 0 || view.Hidden.Contains(arrow))
                {
                    continue;
                }

                foreach (var step in steps)
                {
                    top = Math.Min(top, step.X);
                    bottom = Math.Max(bottom, step.X);
                }
            }
        }

        double below = pageHeight - bottom;
        return below >= top ? (below, pageHeight - below / 2) : (top, top / 2);
    }

    /// <summary>Gives the layers that the arrow skips, and its position in each one.</summary>
    internal IEnumerable<(Layer Layer, double X)> Steps(DagVariable from, DagVariable to) =>
        _steps[(from, to)].Select((step, i) => (_layers[_ranks[from] + 1 + i], step.X));

    /// <summary>Gives the place of the first item after the cause, or of the last one before the effect.</summary>
    internal int FirstPlace(DagVariable from, DagVariable to) => (_steps[(from, to)].FirstOrDefault() ?? _variables[to]).Place;
    internal int LastPlace(DagVariable from, DagVariable to) => (_steps[(from, to)].LastOrDefault() ?? _variables[from]).Place;

    // The arrows that skip two layers or more, each with the layer of its first step.
    private LongArrow[] LongArrows() => [.. _steps.Where(arrow => arrow.Value.Length > 1).Select(arrow =>
        new LongArrow(_variables[arrow.Key.From], _variables[arrow.Key.To], arrow.Value, _ranks[arrow.Key.From] + 1))];

    // Reconstructing an edge from a saved center can round it one step past the required coordinate.
    // On a tall page that step can exceed the usual tolerance, even at the bottom page margin.
    private double FitLimit(double required, int gaps = 1)
    {
        double limit = required - gaps * LayeredLayout.FitTolerance(_em);
        return limit == required && double.IsFinite(required) ? Math.BitDecrement(required) : limit;
    }

    // Spaces the free layers evenly between the pinned layers and the page edges. Gives the least height of the page, or null
    // if the pinned layers leave too little room. Without a page height, it does not place the layers below the last pin.
    private double? SpreadLayers(double? pageHeight)
    {
        double gap = LayerGap * _em;
        // A page edge needs only a quarter of an em. Take it as the edge of another layer that is partly off the page.
        double outside = gap - _em / 4;
        double bottom = -outside;
        double height = 0;
        int first = 0;
        for (int i = 0; i < _layers.Length; i++)
        {
            if (!_layers[i].HasPins)
            {
                height += _layers[i].FreeHeight;
                continue;
            }

            int gapCount = i - first + 1;
            double earliestTop = bottom + height + gapCount * gap;
            _layers[i].Place(earliestTop);
            double space = (_layers[i].Top - bottom - height) / gapCount;
            if (space <= 0 || _layers[i].Top < FitLimit(earliestTop, gapCount))
            {
                return null;
            }

            Fill(i, space);
            (bottom, height, first) = (_layers[i].Bottom, 0, i + 1);
        }

        int gaps = _layers.Length - first + 1;
        if (pageHeight is { } page)
        {
            Fill(_layers.Length, (page + outside - bottom - height) / gaps);
        }

        return bottom + height + gaps * gap - outside;

        void Fill(int end, double space)
        {
            // Sum the heights and multiply the gap as in the fit check. Adding one gap at a time can round
            // the last layer past the page margin and prevent the diagram from reusing its own positions.
            double used = 0;
            for (int i = first; i < end; i++)
            {
                double top = bottom + used + (i - first + 1) * space;
                used += _layers[i].Place(top);
            }
        }
    }
}
