// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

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
}
