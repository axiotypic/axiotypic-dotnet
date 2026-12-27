// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Xml;

namespace Axiotypic.Plot;

/// <summary>A panel with a title, ready to prepare and draw.</summary>
/// <remarks>
/// A figure never changes, and threads can share one. Changes return a new figure that shares the data it keeps.
/// Figures are equal when they have equal panels and the same title, description and theme. Comparing them can read
/// every value.
/// </remarks>
public sealed class Figure
{
    private Figure(ImmutableArray<Panel> panels, string? title, string? description = null, PlotTheme theme = PlotTheme.Light)
    {
        Panels = panels;
        Title = title;
        Description = description;
        Theme = theme;
    }

    /// <summary>Gets the panels. A figure contains one panel.</summary>
    public ImmutableArray<Panel> Panels { get; }

    internal string? Title { get; }

    internal string? Description { get; }

    internal PlotTheme Theme { get; }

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
        return new(Panels, title, Description, Theme);
    }

    /// <summary>Returns a figure with a description for a screen reader. By default it uses the summary of the data.</summary>
    /// <exception cref="ArgumentException">The description is blank or contains characters XML cannot represent.</exception>
    public Figure WithDescription(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        try
        {
            XmlConvert.VerifyXmlChars(description);
        }
        catch (XmlException error)
        {
            throw new ArgumentException("Use only characters that XML can represent.", nameof(description), error);
        }

        return new(Panels, Title, description, Theme);
    }

    /// <summary>Returns the same figure in the light or dark theme.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The theme is unknown.</exception>
    public Figure WithTheme(PlotTheme theme)
    {
        return Enum.IsDefined(theme)
            ? new(Panels, Title, Description, theme)
            : throw new ArgumentOutOfRangeException(nameof(theme));
    }

    /// <summary>Returns a figure with another layer in the place of the one that has a key.</summary>
    /// <remarks>It keeps the title, the axes and the other layers. See <see cref="Panel.ReplaceLayer"/>.</remarks>
    /// <inheritdoc cref="Panel.ReplaceLayer"/>
    public Figure ReplaceLayer(string key, Layer layer)
    {
        // Keys are unique only within a panel. A figure with several panels will have to report a key that two of them use.
        return new([Panels.Single().ReplaceLayer(key, layer)], Title, Description, Theme);
    }

    /// <summary>Checks the figure and works out its limits and tables. It chooses no size and draws nothing.</summary>
    /// <remarks>
    /// <para>
    /// The limits of an axis with none of its own are the smallest and the largest value that the layers draw. If there is
    /// only one value, they are one step to each side of it. The step is 1 for zero and for integer types, and a tenth of the
    /// magnitude for other types. With no values a linear axis has no limits, and that is not a problem.
    /// </para>
    /// <para>
    /// A point, line, bar or rectangle skips a row with a missing coordinate. Such a row does not count for the limits and
    /// breaks a line. Counts and histograms reject missing values unless you request <see cref="MissingValues.Omit"/>.
    /// Linear axes compare values exactly, even when the layers have different number types.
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

    /// <summary>Says whether another figure has equal panels and the same title, description and theme.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Figure other && Title == other.Title && Description == other.Description
                && Theme == other.Theme && Panels.AsSpan().SequenceEqual(other.Panels.AsSpan()));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Title);
        hash.Add(Description);
        hash.Add(Theme);
        foreach (var panel in Panels)
        {
            hash.Add(panel);
        }

        return hash.ToHashCode();
    }
}
