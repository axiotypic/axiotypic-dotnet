// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Drawing;
using Axiotypic.Typography;

namespace Axiotypic.Plot;

/// <summary>A checked figure, with its limits and tables worked out. Make one with <see cref="Figure.Prepare"/>.</summary>
/// <remarks>
/// It keeps every value in the caller's own type, and has no sizes or positions on a page. It never changes, and threads can
/// share one.
/// </remarks>
public sealed class PreparedFigure
{
    internal PreparedFigure(string? title, ImmutableArray<PreparedPanel> panels)
    {
        Title = title;
        Panels = panels;
    }

    /// <summary>Gets whether the figure has no data to draw. The page then shows only the axes and the titles.</summary>
    /// <remarks>
    /// A figure is empty when no layer has a row in which every value is present. It can have no layers, layers with no rows,
    /// or only missing values. Limits that the caller gives an axis do not change this. A figure whose rows are all outside its
    /// limits has data, so it is not empty.
    /// </remarks>
    public bool IsEmpty => Panels.All(panel => panel.Layers.All(layer => layer.Runs.IsEmpty));

    internal string? Title { get; }

    internal ImmutableArray<PreparedPanel> Panels { get; }

    /// <summary>Returns the table of the layer that has a key.</summary>
    /// <param name="key">The key of a layer that draws a statistic, such as a fitted line.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// No layer has the key, or the layer draws the caller's own values and so has no table.
    /// </exception>
    public PreparedTable Table(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        // Keys are unique only within a panel. A figure with several panels will have to report a key that two of them use.
        var layers = Panels.Single().Layers;
        var layer = layers.FirstOrDefault(layer => layer.Key == key);
        if (layer?.Table is { } table)
        {
            return table;
        }

        var keys = string.Join(", ", layers.Where(layer => layer.Table is not null).Select(layer => $"'{layer.Key}'"));
        var problem = layer is null
            ? $"The figure has no layer with the key '{key}'."
            : $"The layer '{key}' draws the values that it was given, so it has no table.";
        throw new ArgumentException(
            $"{problem} {(keys.Length == 0 ? "No layer has a table." : $"The layers with a table are {keys}.")}",
            nameof(key));
    }

    /// <summary>Chooses the ticks and margins for a page, and draws the figure on it.</summary>
    /// <remarks>
    /// <para>
    /// Ticks are 1, 2, 2.5 or 5 times a power of ten apart. An axis gets at least two and at most eleven, and fewer on a small
    /// page. An axis with no limits gets none.
    /// </para>
    /// <para>
    /// Points and lines stop at the limits of the axes. A point on a limit is drawn whole, and a line is cut where it leaves.
    /// </para>
    /// <para>
    /// The picture has room for the titles and the tick labels, but does not show them yet. Until it does, the room is an
    /// estimate from the size of the style. The font, the language and the features make no difference.
    /// </para>
    /// </remarks>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="PlotException">
    /// The page is too small. The exception lists each title that does not fit and each axis that is too short.
    /// </exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public PlotLayout Layout(SizeD size, TextStyle style)
    {
        return TryLayout(size, style, out var layout, out var diagnostics) ? layout : throw new PlotException(diagnostics);
    }

    /// <summary>Draws the figure as <see cref="Layout"/> does, and returns the problems as values.</summary>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <param name="layout">The result, or null when the page is too small.</param>
    /// <param name="diagnostics">
    /// Every problem that was found. On success it equals <see cref="PlotLayout.Diagnostics"/>.
    /// </param>
    /// <returns>True when everything fits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public bool TryLayout(
        SizeD size,
        TextStyle style,
        [NotNullWhen(true)] out PlotLayout? layout,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(style);
        layout = FigureLayout.Create(this, size, new EstimatedTextMeasurer(style), out diagnostics);
        return layout is not null;
    }
}
