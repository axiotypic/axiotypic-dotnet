// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>A panel with a title and a culture for its labels, ready to prepare and draw.</summary>
/// <remarks>
/// A figure never changes, and threads can share one. Each method returns a new figure that shares the data it keeps. Two
/// figures are equal when they have equal panels, the same title and the same culture. Comparing them can read every value.
/// </remarks>
public sealed class Figure
{
    private Figure(ImmutableArray<Panel> panels, string? title, LabelCulture culture)
    {
        Panels = panels;
        Title = title;
        Culture = culture;
    }

    /// <summary>Gets the panels. There is one, until grids and facets arrive.</summary>
    public ImmutableArray<Panel> Panels { get; }

    internal string? Title { get; }

    internal LabelCulture Culture { get; }

    /// <summary>Makes a figure with one panel.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="panel"/> is null.</exception>
    public static Figure Single(Panel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        return new([panel], null, LabelCulture.Invariant);
    }

    /// <summary>Returns a figure with this title and the same panels.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Figure WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Panels, title, Culture);
    }

    /// <summary>Returns a figure whose tick labels write numbers as a culture does. The panels and the title stay the same.</summary>
    /// <remarks>
    /// <para>
    /// The decimal separator and the minus sign come from the <see cref="CultureInfo.NumberFormat"/> of the culture. Digits stay
    /// 0 to 9, and thousands are not grouped. The titles are the caller's own text, so they do not change.
    /// </para>
    /// <para>
    /// The labels of a figure use the invariant culture until this sets another. They never depend on
    /// <see cref="CultureInfo.CurrentCulture"/>. .NET takes the data of most cultures from the machine, so two machines can
    /// write a label differently. For the same label everywhere, set the separator and the sign on a copy of the invariant
    /// culture.
    /// </para>
    /// </remarks>
    /// <param name="culture">The culture. The figure keeps a copy, so a later change to it has no effect.</param>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is null.</exception>
    public Figure WithCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return new(Panels, Title, LabelCulture.Create(culture));
    }

    /// <summary>Returns a figure with another layer in the place of the one that has a key.</summary>
    /// <remarks>It keeps the title, the culture, the axes and the other layers. See <see cref="Panel.ReplaceLayer"/>.</remarks>
    /// <inheritdoc cref="Panel.ReplaceLayer"/>
    public Figure ReplaceLayer(string key, Layer layer)
    {
        // Keys are unique only within a panel. A figure with several panels will have to report a key that two of them use.
        return new([Panels.Single().ReplaceLayer(key, layer)], Title, Culture);
    }

    /// <summary>Checks the figure and works out its limits and tables. It chooses no size and draws nothing.</summary>
    /// <remarks>
    /// <para>
    /// The limits of an axis with none of its own are the smallest and the largest value that the layers draw. If there is
    /// only one value, they are one step to each side of it. The step is 1 for zero and for integer types, and a tenth of the
    /// value for other types. With no values the axis has no limits, and that is not a problem.
    /// </para>
    /// <para>
    /// A row with a missing value in either column is not drawn, does not count for the limits and breaks a line. No value or
    /// limit is rounded, even when the layers have different number types.
    /// </para>
    /// </remarks>
    /// <exception cref="PlotException">The figure has a problem. The exception lists every one that was found.</exception>
    public PreparedFigure Prepare()
    {
        return Preparation.Prepare(this, out var faults) ?? throw new PlotException(faults);
    }

    /// <summary>Checks the figure as <see cref="Prepare"/> does, and returns the problems as values.</summary>
    /// <param name="prepared">The result, or null when the figure has a problem.</param>
    /// <param name="diagnostics">Every problem that was found. It is empty on success.</param>
    /// <returns>True when the figure has no problem.</returns>
    public bool TryPrepare(
        [NotNullWhen(true)] out PreparedFigure? prepared,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        prepared = Preparation.Prepare(this, out diagnostics);
        return prepared is not null;
    }

    /// <summary>Says whether another figure has equal panels, the same title and the same culture.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Figure other
                && Title == other.Title
                && Culture.Equals(other.Culture)
                && Panels.AsSpan().SequenceEqual(other.Panels.AsSpan()));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Title);
        hash.Add(Culture);
        foreach (var panel in Panels)
        {
            hash.Add(panel);
        }

        return hash.ToHashCode();
    }
}
