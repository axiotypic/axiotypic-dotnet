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
    internal PreparedFigure(string? title, LabelCulture culture, ImmutableArray<PreparedPanel> panels)
    {
        Title = title;
        Culture = culture;
        Panels = panels;
    }

    internal string? Title { get; }

    /// <summary>Gets how the labels write their numbers.</summary>
    internal LabelCulture Culture { get; }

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
    /// Each title is centered on the plot area, or as near to that as the page allows. A blank title takes no room. The labels
    /// of the horizontal axis are centered under their ticks, and those of the vertical axis end beside them. If two labels of
    /// an axis would touch, the layout tries fewer ticks.
    /// </para>
    /// <para>
    /// A style that rejects unsupported text stops the layout at a label that has some. The diagnostics list the labels that a
    /// style with <see cref="UnsupportedText.Replace"/> would replace. If the page is also too small, they come first, and the
    /// room for such a label is that of the replacement.
    /// </para>
    /// </remarks>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentException">The size of the text is below about 1e-150 or above about 1e150.</exception>
    /// <exception cref="PlotException">
    /// A label cannot be drawn or the page is too small. The exception lists each part of a label that has a problem, then each
    /// title that does not fit and each axis that is too short.
    /// </exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public PlotLayout Layout(SizeD size, TextStyle style)
    {
        return TryLayout(size, style, out var layout, out var diagnostics) ? layout : throw new PlotException(diagnostics);
    }

    /// <summary>Draws the figure as <see cref="Layout"/> does, and returns the problems as values.</summary>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <param name="layout">The result, or null when a label cannot be drawn or the page is too small.</param>
    /// <param name="diagnostics">
    /// Every problem that stops the layout. On success it equals <see cref="PlotLayout.Diagnostics"/>.
    /// </param>
    /// <returns>True when there is a layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentException">The size of the text is below about 1e-150 or above about 1e150.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public bool TryLayout(
        SizeD size,
        TextStyle style,
        [NotNullWhen(true)] out PlotLayout? layout,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(style);
        layout = FigureLayout.Create(this, size, new LabelLines(style), out diagnostics);
        return layout is not null;
    }
}
