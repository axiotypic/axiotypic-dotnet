// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography;

namespace Axiotypic.Plot;

/// <summary>One problem with a figure. Each location is null where it does not apply.</summary>
public sealed class PlotDiagnostic
{
    internal PlotDiagnostic(
        PlotDiagnosticCode code, string message, string? panel = null, string? layer = null, string? channel = null, int? row = null)
    {
        Code = code;
        Message = message;
        Panel = panel;
        Layer = layer;
        Channel = channel;
        Row = row;
    }

    /// <summary>Gets the kind of problem.</summary>
    public PlotDiagnosticCode Code { get; }

    /// <summary>Gets a description for a person. It shortens a long key or title. The wording can change between versions.</summary>
    public string Message { get; }

    /// <summary>Gets the panel key. Cell numbers start at one and count blank cells too. Page problems and surfaces have no key.</summary>
    public string? Panel { get; }

    /// <summary>Gets the key of the layer. It is null for a problem with an axis, with the page or with a surface.</summary>
    public string? Layer { get; }

    /// <summary>Gets the channel, which is <c>x</c> for horizontal positions, <c>y</c> for vertical ones, <c>legend</c> for a
    /// legend entry and <c>label</c> for a label of a text layer or a contour.</summary>
    /// <remarks>
    /// On a surface, <c>x</c> and <c>y</c> are the two inputs and <c>z</c> is the value. It is null for a problem with the title of
    /// the figure.
    /// </remarks>
    public string? Channel { get; }

    /// <summary>Gets the row in the source, counted from zero.</summary>
    /// <remarks>
    /// For a step of an empirical distribution it is the first row with that value. A Q–Q plot reports the row before sorting.
    /// A calculated value such as a count, quartile or fitted endpoint has no source row. Neither does a rule, a contour or a sampled
    /// function. For a value of a surface or of a matrix it is the row of its table.
    /// </remarks>
    public int? Row { get; }

    /// <summary>Gets the original label when the problem is with unsupported text or an overlap.</summary>
    public string? Label { get; internal init; }

    /// <summary>Gets the label that this one overlaps.</summary>
    /// <remarks>
    /// It is null for any other problem. It is also null for the last warning of a panel with many overlaps, which says that the
    /// others are not listed.
    /// </remarks>
    public OverlappedLabel? Overlapped { get; internal init; }

    /// <summary>Gets the reason, severity and range reported by Typography for this label.</summary>
    /// <remarks>A warning does not stop the layout. One label can have both warnings and errors, each in its own diagnostic.</remarks>
    public TextDiagnostic? Text { get; internal init; }
}
