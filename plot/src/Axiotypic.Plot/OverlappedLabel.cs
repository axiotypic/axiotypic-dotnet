// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The other label of an overlap, which is an earlier label of a text layer or the label of a tick.</summary>
public sealed class OverlappedLabel
{
    internal OverlappedLabel(string label, string channel, string? layer, int? row)
    {
        Label = label;
        Channel = channel;
        Layer = layer;
        Row = row;
    }

    /// <summary>Gets the text of the label. For a tick it is the text on the page.</summary>
    public string Label { get; }

    /// <summary>Gets the channel, which is <c>label</c> for a label of a text layer, and <c>x</c> or <c>y</c> for a tick of that
    /// axis.</summary>
    public string Channel { get; }

    /// <summary>Gets the key of the text layer, which can be the layer of the diagnostic. It is null for a tick.</summary>
    public string? Layer { get; }

    /// <summary>Gets the row in the source of that layer, counted from zero. It is null for a tick.</summary>
    public int? Row { get; }
}
