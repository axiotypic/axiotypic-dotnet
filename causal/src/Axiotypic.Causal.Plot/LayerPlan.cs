// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>The positions of the variables, and of the skipping arrows in each layer that they pass through.</summary>
internal sealed class LayerPlan
{
    private readonly Dictionary<DagVariable, int> _ranks;
    private readonly Dictionary<DagVariable, LayerItem> _variables = [];
    private readonly Dictionary<(DagVariable From, DagVariable To), LayerItem[]> _steps = [];
    private readonly Layer[] _layers;
    private double _height;

    private LayerPlan(DagLayout layout, Dictionary<DagVariable, int> ranks, Dictionary<DagVariable, double> widths)
    {
        var graph = layout.Graph;
        _ranks = ranks;
        _layers = [.. Enumerable.Range(0, ranks.Values.DefaultIfEmpty(-1).Max() + 1).Select(_ => new Layer())];
        foreach (var variable in graph.Variables)
        {
            PointD? pin = layout.Pins.TryGetValue(variable, out var center) ? center : null;
            var item = new LayerItem(_variables.Count, variable, widths[variable], pin);
            _variables.Add(variable, item);
            _layers[ranks[variable]].Items.Add(item);
        }

        foreach (var from in graph.Variables)
        {
            foreach (var to in graph.Children(from))
            {
                LayerItem[] steps = [.. Enumerable.Range(0, ranks[to] - ranks[from] - 1)
                    .Select(_ => new LayerItem(_variables[from].Declaration, null, 0, null))];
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

    /// <summary>Gets why the page or the pins cannot hold these layers, or null if they fit.</summary>
    internal string? Problem { get; private set; }

    internal static LayerPlan Create(DagLayout layout, Dictionary<DagVariable, int> ranks,
        Dictionary<DagVariable, double> widths, double height, SizeD page, double em)
    {
        var plan = new LayerPlan(layout, ranks, widths) { _height = height };
        // Look for the common problems first, because ordering a large graph takes much longer.
        plan.Problem = plan.PlaceLayers(height, page.Height, em)
            ?? plan._layers.Select(layer => LayerPlacement.FindProblem(layer, page.Width, em))
                .FirstOrDefault(problem => problem is not null);
        if (plan.Problem is null)
        {
            LayerOrder.Reduce(plan._layers, plan.LongArrows(), page.Width, em);
            plan.Problem = LayerPlacement.Place(plan._layers, page.Width, em);
        }

        if (plan.Problem is null)
        {
            foreach (var ((from, _), steps) in plan._steps)
            {
                LayerPlacement.Straighten(steps, plan._layers, ranks[from] + 1, page.Width, em);
            }
        }

        return plan;
    }

    internal PointD Center(DagVariable variable) => _variables[variable] is { Pin: { } pin } ? pin
        : new(_variables[variable].X, LayerOf(variable).Top + _height / 2);

    internal Layer LayerOf(DagVariable variable) => _layers[_ranks[variable]];

    /// <summary>Gives the layers that the arrow skips, and its position in each one.</summary>
    internal IEnumerable<(Layer Layer, double X)> Steps(DagVariable from, DagVariable to) =>
        _steps[(from, to)].Select((step, i) => (_layers[_ranks[from] + 1 + i], step.X));

    /// <summary>Gives the place of the first item after the cause, or of the last one before the effect.</summary>
    internal int FirstPlace(DagVariable from, DagVariable to) => (_steps[(from, to)].FirstOrDefault() ?? _variables[to]).Place;
    internal int LastPlace(DagVariable from, DagVariable to) => (_steps[(from, to)].LastOrDefault() ?? _variables[from]).Place;

    // The arrows that skip two layers or more, each with the layer of its first step.
    private LongArrow[] LongArrows() => [.. _steps.Where(arrow => arrow.Value.Length > 1).Select(arrow =>
        new LongArrow(_variables[arrow.Key.From], _variables[arrow.Key.To], arrow.Value, _ranks[arrow.Key.From] + 1))];

    private string? PlaceLayers(double height, double pageHeight, double em)
    {
        // Interpolate free layers between the page edges and the nearest fixed layers.
        double step = height + 1.6 * em;
        double margin = height / 2 + em / 4;
        double last = margin - step;
        int previous = -1;
        for (int i = 0; i <= _layers.Length; i++)
        {
            bool end = i == _layers.Length;
            if (!end && !_layers[i].Pinned.Any())
            {
                continue;
            }

            double next = end ? pageHeight - margin + step : _layers[i].Pinned.Min(item => item.Pin!.Value.Y);
            double spacing = (next - last) / (i - previous);
            if (spacing < step - LayeredLayout.FitTolerance(em) && _layers.Length > 0)
            {
                return previous < 0 && end
                    ? "The page is too short for all layers and their arrows."
                    : "Pinned layers overlap or leave too little room for nodes and arrows on this page.";
            }

            for (int j = previous + 1; j < i; j++)
            {
                double y = last + spacing * (j - previous);
                _layers[j].Top = y - height / 2;
                _layers[j].Bottom = y + height / 2;
            }

            if (!end)
            {
                last = _layers[i].Pinned.Max(item => item.Pin!.Value.Y);
                _layers[i].Top = next - height / 2;
                _layers[i].Bottom = last + height / 2;
                previous = i;
            }
        }

        return null;
    }
}
