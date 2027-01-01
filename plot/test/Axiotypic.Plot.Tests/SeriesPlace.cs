// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.Tests;

/// <summary>Gives a layer a later place among the series of a panel, for tests of the default styles.</summary>
internal static class SeriesPlace
{
    // These draw nothing, so only the place of the layer after them changes.
    private static readonly Layer _empty = Mark.Points(Column.Copy(Array.Empty<int>()), Column.Copy(Array.Empty<int>()));

    private static readonly Layer _emptyBars = Mark.Bars(Array.Empty<string>(), Array.Empty<int>());

    /// <summary>Gets a layer that draws nothing, for an axis of numbers or of categories.</summary>
    public static Layer Empty(bool categories) => categories ? _emptyBars : _empty;

    /// <summary>Prepares a panel in which a layer comes after a number of other series.</summary>
    /// <param name="place">The number of series before the layer.</param>
    /// <param name="layer">The layer. This gives it a title, because only a titled layer takes a style.</param>
    /// <param name="categories">Whether the layer has a category axis.</param>
    /// <param name="legend">Whether to keep the legend entry of the layer. The other series never have one.</param>
    /// <param name="theme">The theme of the figure.</param>
    /// <param name="axis">Both axes, or null for axes that take their limits from the layer.</param>
    public static PreparedFigure Prepare(
        int place, Layer layer, bool categories = false, bool legend = false, PlotTheme theme = PlotTheme.Light, Axis? axis = null)
    {
        var empty = Empty(categories);
        var others = Enumerable.Range(0, place).Select(i => empty.WithTitle($"Series {i}"));

        // The empty layer at the end keeps the ticks of a count the same when no other layer comes before it.
        var all = Panel.Create([.. others, layer.WithTitle("Series"), empty]);
        var figure = Figure.Single(axis is null ? all : all.WithX(axis).WithY(axis)).WithTheme(theme).Prepare();
        var panel = figure.Panels[0];

        // Preparation has chosen the styles, so the titles can go. A legend for the others would depend on the place.
        var layers = panel.Layers.Select((prepared, i) => i == place && legend ? prepared : prepared with { Title = null });
        return new(figure.Title, [panel with { Layers = [.. layers] }], figure.Shape, figure.Description, figure.Style);
    }
}
