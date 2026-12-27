// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Typography;

namespace Axiotypic.Plot;

/// <summary>A checked figure, with its limits and tables worked out. Make one with <see cref="Figure.Prepare"/>.</summary>
/// <remarks>
/// Original numeric values retain their types. Category positions use zero-based indices. Page sizes and positions
/// are chosen at layout. Threads can share a prepared figure.
/// </remarks>
public sealed class PreparedFigure
{
    internal PreparedFigure(string? title, ImmutableArray<PreparedPanel> panels, string? description = null, PlotTheme theme = PlotTheme.Light)
    {
        Title = title;
        Panels = panels;
        Description = description;
        Theme = theme;
    }

    /// <summary>Gets whether the figure has no data to draw.</summary>
    /// <remarks>
    /// A figure is empty when preparation leaves no rows to draw. For example, a histogram contributes no rows if all
    /// observations fall outside its bin edges. Clipping marks to fixed axis limits during layout does not affect this value.
    /// </remarks>
    public bool IsEmpty => Panels.All(panel => panel.Layers.All(layer => layer.Runs.IsEmpty));

    internal string? Title { get; }

    internal string? Description { get; }

    internal PlotTheme Theme { get; }

    /// <summary>Gets the axis limits or categories and the number of prepared rows per layer, before clipping.</summary>
    /// <remarks>Includes the layer key for an untitled layer. Counts and histograms describe the groups they draw.</remarks>
    public string Summary
    {
        get
        {
            var panel = Panels.Single();
            var layers = panel.Layers.Select(layer =>
            {
                var count = layer.Runs.Sum(run => run.Length);
                var name = string.IsNullOrWhiteSpace(layer.Title) ? layer.Key : layer.Title;
                if (layer.IsRange || layer.Kind == MarkKind.Band)
                {
                    var kind = layer.Kind switch
                    {
                        MarkKind.Band => "band",
                        MarkKind.RangeX => layer.Caps ? "horizontal error bars" : "horizontal ranges",
                        _ => layer.Caps ? "vertical error bars" : "vertical ranges",
                    };
                    var unit = count == 1 ? "interval" : "intervals";
                    return string.Create(CultureInfo.InvariantCulture, $"{name} ({kind}), {count} {unit}.");
                }

                return string.Create(CultureInfo.InvariantCulture, $"{name} ({layer.Kind}), {count} rows.");
            });
            return $"{(IsEmpty ? "No usable rows. " : "")}{Describe(panel.X, "X")} {Describe(panel.Y, "Y")} {string.Join(" ", layers)}".TrimEnd();

            static string Describe(PreparedScale scale, string name)
            {
                var label = string.IsNullOrWhiteSpace(scale.Title) ? name : scale.Title;
                if (!scale.Categories.IsEmpty)
                {
                    return $"{label} categories include {string.Join(", ", scale.Categories)}.";
                }

                return scale.Domain is { } domain
                    ? $"{label} from {domain.Start} to {domain.End}."
                    : $"{label} has no limits.";
            }
        }
    }

    internal ImmutableArray<PreparedPanel> Panels { get; }

    /// <summary>Returns the table of the layer that has a key.</summary>
    /// <param name="key">The key of a layer that draws a statistic, range or band.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// No layer has the key, or the layer has no table.
    /// </exception>
    public PreparedTable GetTable(string key)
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

    /// <summary>Looks for the table behind the layer with the given key.</summary>
    /// <param name="key">The layer key, with the same capitalization.</param>
    /// <param name="table">The table on success, or null otherwise.</param>
    /// <returns>False for an unknown key or a layer without a table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public bool TryGetTable(string key, [NotNullWhen(true)] out PreparedTable? table)
    {
        ArgumentNullException.ThrowIfNull(key);
        table = Panels.Single().Layers.FirstOrDefault(layer => layer.Key == key)?.Table;
        return table is not null;
    }

    /// <summary>Chooses the ticks and margins for a page, and draws the figure on it.</summary>
    /// <remarks>
    /// <para>
    /// Linear ticks are 1, 2, 2.5 or 5 times a power of ten apart. A linear axis with limits gets two to eleven ticks.
    /// A category axis gets one tick per level. An axis with no limits gets none.
    /// </para>
    /// <para>
    /// Points and lines stop at the limits of the axes. A point on a limit is drawn whole, and a line is cut where it leaves.
    /// </para>
    /// <para>
    /// Labels use invariant numbers and the given font. Replacement glyphs are listed in the layout diagnostics.
    /// </para>
    /// </remarks>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="PlotException">
    /// A label is unsupported or the page is too small. The exception lists each title that does not fit and each axis that is too short.
    /// </exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public PlotLayout Layout(SizeD size, TextStyle style)
    {
        return TryLayout(size, style, out var layout, out var diagnostics) ? layout : throw new PlotException(diagnostics);
    }

    /// <summary>Draws the figure as <see cref="Layout(SizeD, TextStyle)"/> does, and returns the problems as values.</summary>
    /// <param name="size">The size of the page, in logical units.</param>
    /// <param name="style">How to set the titles and the labels.</param>
    /// <param name="layout">The result, or null when a label is unsupported or the page is too small.</param>
    /// <param name="diagnostics">
    /// Every problem that was found. On success it equals <see cref="PlotLayout.Diagnostics"/>.
    /// </param>
    /// <returns>True when every label is supported and everything fits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public bool TryLayout(
        SizeD size,
        TextStyle style,
        [NotNullWhen(true)] out PlotLayout? layout,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        return TryLayout(size, style, CultureInfo.InvariantCulture, out layout, out diagnostics);
    }

    /// <summary>Draws with the given decimal separator and negative sign on numerical ticks.</summary>
    /// <exception cref="ArgumentNullException">The style or culture is null.</exception>
    /// <exception cref="PlotException">A label is unsupported or the page is too small.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public PlotLayout Layout(SizeD size, TextStyle style, CultureInfo culture)
    {
        return TryLayout(size, style, culture, out var layout, out var diagnostics) ? layout : throw new PlotException(diagnostics);
    }

    /// <summary>Tries to draw with the given number culture. On success, diagnostics lists warnings only.</summary>
    /// <exception cref="ArgumentNullException">The style or culture is null.</exception>
    /// <exception cref="OverflowException">The page is so large that a double cannot hold a coordinate of the drawing.</exception>
    public bool TryLayout(
        SizeD size,
        TextStyle style,
        CultureInfo culture,
        [NotNullWhen(true)] out PlotLayout? layout,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(culture);
        layout = FigureLayout.Create(this, size, new LabelMeasurer(style, culture.NumberFormat), out diagnostics);
        return layout is not null;
    }
}
