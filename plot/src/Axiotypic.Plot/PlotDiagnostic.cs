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

    /// <summary>Gets the panel key. Cell numbers start at one and count blank cells too. Page problems have no key.</summary>
    public string? Panel { get; }

    /// <summary>Gets the key of the layer. It is null for a problem with an axis or with the page.</summary>
    public string? Layer { get; }

    /// <summary>Gets the channel, which is <c>x</c> for horizontal positions, <c>y</c> for vertical ones, <c>legend</c> for a
    /// legend entry and <c>label</c> for a label of a text layer.</summary>
    /// <remarks>It is null for a problem with the title of the figure. If two texts overlap, it is the channel of the one below.</remarks>
    public string? Channel { get; }

    /// <summary>Gets the row in the source, counted from zero.</summary>
    /// <remarks>
    /// For a step of an empirical distribution it is the first row with that value. A Q–Q plot reports the row before sorting.
    /// A calculated value such as a count, quartile or fitted endpoint has no source row. Neither does a rule or a sampled function.
    /// </remarks>
    public int? Row { get; }

    /// <summary>Gets the key of the layer with the other label, for two labels of text layers that overlap.</summary>
    /// <remarks>
    /// <see cref="Layer"/> and <see cref="Row"/> give the later label, which is on top. If a label covers a tick label, a title or a
    /// legend entry, this is null and <see cref="Channel"/> says where that text belongs.
    /// </remarks>
    public string? OtherLayer { get; internal init; }

    /// <summary>Gets the row of the other label in its source, counted from zero, or null where <see cref="OtherLayer"/> is null.</summary>
    public int? OtherRow { get; internal init; }

    /// <summary>Gets the original label when the problem is with text.</summary>
    public string? Label { get; internal init; }

    /// <summary>Gets the reason and range reported by Typography for this label.</summary>
    public TextDiagnostic? Text { get; internal init; }
}
