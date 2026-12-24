// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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

    /// <summary>Gets a description for a person. It shortens a long key. The wording can change between versions.</summary>
    public string Message { get; }

    /// <summary>Gets the key of the panel. The first panel of a figure is <c>panel-1</c>.</summary>
    public string? Panel { get; }

    /// <summary>Gets the key of the layer. It is null for a problem with the limits of an axis.</summary>
    public string? Layer { get; }

    /// <summary>Gets the channel, which is <c>x</c> for horizontal positions and <c>y</c> for vertical ones.</summary>
    public string? Channel { get; }

    /// <summary>Gets the row in the source, counted from zero.</summary>
    public int? Row { get; }
}
