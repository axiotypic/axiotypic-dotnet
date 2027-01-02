// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>Finds the marks that a reader can select, where the painter draws them.</summary>
internal static class PlacedItems
{
    // A hand cannot hit a small marker exactly.
    private const double PointerReach = 8;

    /// <summary>Finds the panel whose bounds contain a position, or returns -1.</summary>
    public static int FindPanel(PlotLayout layout, PointD position)
    {
        var panels = layout.Panels;
        for (var i = 0; i < panels.Length; i++)
        {
            if (panels[i].Bounds.Contains(position))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Finds the items at a position in one panel, with the best match first.</summary>
    public static ImmutableArray<PlotItem> Find(PreparedFigure figure, int panelIndex, PanelLayout place, PointD position)
    {
        if (place is not { X: { } x, Y: { } y })
        {
            return [];
        }

        var points = new List<(double Distance, int Layer, int Index)>();
        var bins = new List<(int Layer, int Index)>();
        var layers = figure.Panels[panelIndex].Layers;
        for (var i = 0; i < layers.Length; i++)
        {
            var layer = layers[i];
            if (!CanSelect(figure, layer))
            {
                continue;
            }

            var reach = layer.IsHistogram ? 0 : Math.Max(PointerReach, PanelPainter.Symbol(layer).Reach);
            foreach (var index in Indices(layer))
            {
                if (Locate(layer, index, x, y) is not { } box)
                {
                    continue;
                }

                // The edges of a bar belong to it, also the last one.
                if (layer.IsHistogram && position.X >= box.Left && position.X <= box.Right && position.Y >= box.Top && position.Y <= box.Bottom)
                {
                    bins.Add((i, index));
                }
                else if (!layer.IsHistogram && double.Hypot(box.X - position.X, box.Y - position.Y) is var distance && distance <= reach)
                {
                    points.Add((distance, i, index));
                }
            }
        }

        return
        [
            .. points.OrderBy(hit => hit.Distance).ThenByDescending(hit => hit.Layer).ThenByDescending(hit => hit.Index)
                .Select(hit => new PlotItem(figure, panelIndex, layers[hit.Layer], hit.Index)),
            .. bins.OrderByDescending(hit => hit.Layer).ThenByDescending(hit => hit.Index)
                .Select(hit => new PlotItem(figure, panelIndex, layers[hit.Layer], hit.Index)),
        ];
    }

    /// <summary>Returns the rectangle around an item, or null if the layout does not draw it.</summary>
    public static RectD? GetBounds(PreparedFigure figure, PanelLayout place, PlotItem item)
    {
        if (place is not { X: { } x, Y: { } y } || !CanSelect(figure, item.Source) || Locate(item.Source, item.Index, x, y) is not { } box)
        {
            return null;
        }

        if (item.Source.IsHistogram)
        {
            return box;
        }

        var half = PanelPainter.Symbol(item.Source).Reach + Marker.OutlineWidth;
        return new(box.X - half, box.Y - half, 2 * half, 2 * half);
    }

    /// <summary>Finds the nearest visible item from an index on, upward with a step of 1 or downward with -1. Returns null if there is none.</summary>
    /// <remarks>It needs no page, because the size of the page does not decide which marks are within the limits.</remarks>
    public static PlotItem? FindVisible(PreparedFigure figure, int panelIndex, PreparedLayer layer, int from, int step)
    {
        var panel = figure.Panels[panelIndex];
        if (!CanSelect(figure, layer) || panel.X.Domain is not { } horizontal || panel.Y.Domain is not { } vertical)
        {
            return null;
        }

        var (x, y) = (new PlotScale(horizontal, 0, 1, panel.X.Kind), new PlotScale(vertical, 0, 1, panel.Y.Kind));
        foreach (var run in step > 0 ? layer.Runs : layer.Runs.Reverse())
        {
            var last = run.Start + run.Length - 1;
            for (var index = step > 0 ? Math.Max(from, run.Start) : Math.Min(from, last); index >= run.Start && index <= last; index += step)
            {
                if (Locate(layer, index, x, y) is not null)
                {
                    return new(figure, panelIndex, layer, index);
                }
            }
        }

        return null;
    }

    /// <summary>Says whether a layer has items and is drawn.</summary>
    private static bool CanSelect(PreparedFigure figure, PreparedLayer layer) =>
        (layer.Kind == MarkKind.Points || layer.IsHistogram) && PanelPainter.Color(layer, figure.Style.Theme).A > 0;

    private static IEnumerable<int> Indices(PreparedLayer layer) => layer.Runs.SelectMany(run => Enumerable.Range(run.Start, run.Length));

    /// <summary>Returns the bar of a bin, or the center of a point as an empty rectangle. It is null if the painter draws nothing.</summary>
    private static RectD? Locate(PreparedLayer layer, int index, PlotScale x, PlotScale y)
    {
        var channels = layer.Channels;
        if (!layer.IsHistogram)
        {
            return x.Place(channels[0], index, out var left) == 0 && y.Place(channels[1], index, out var top) == 0
                ? new(left, top, 0, 0)
                : null;
        }

        if (!PanelPainter.HasVisibleBar(layer, index, x, y))
        {
            return null;
        }

        var (a, b) = (x.Clamped(channels[0].ReadExact(index)), x.Clamped(channels[1].ReadExact(index)));
        var (c, d) = (y.Clamped(channels[2].ReadExact(index)), y.Clamped(channels[3].ReadExact(index)));
        return RectD.FromCorners(new(a, c), new(b, d));
    }
}
