// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>A panel with a title, ready to prepare and draw.</summary>
/// <remarks>
/// A figure never changes, and threads can share one. Each method returns a new figure that shares the data it keeps. Two
/// figures are equal when they have equal panels and the same title. Comparing them can read every value.
/// </remarks>
public sealed class Figure
{
    private Figure(ImmutableArray<Panel> panels, string? title)
    {
        Panels = panels;
        Title = title;
    }

    /// <summary>Gets the panels. There is one, until grids and facets arrive.</summary>
    public ImmutableArray<Panel> Panels { get; }

    internal string? Title { get; }

    /// <summary>Makes a figure with one panel.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="panel"/> is null.</exception>
    public static Figure Single(Panel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        return new([panel], null);
    }

    /// <summary>Returns a figure with this title and the same panels.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Figure WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Panels, title);
    }

    /// <summary>Returns a figure with another layer in the place of the one that has a key.</summary>
    /// <remarks>It keeps the title, the axes and the other layers. See <see cref="Panel.ReplaceLayer"/>.</remarks>
    /// <inheritdoc cref="Panel.ReplaceLayer"/>
    public Figure ReplaceLayer(string key, Layer layer)
    {
        // Keys are unique only within a panel. A figure with several panels will have to report a key that two of them use.
        return new([Panels.Single().ReplaceLayer(key, layer)], Title);
    }

    /// <summary>Says whether another figure has equal panels and the same title.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Figure other && Title == other.Title && Panels.AsSpan().SequenceEqual(other.Panels.AsSpan()));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Title);
        foreach (var panel in Panels)
        {
            hash.Add(panel);
        }

        return hash.ToHashCode();
    }
}
