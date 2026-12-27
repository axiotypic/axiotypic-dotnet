// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>A diagram at one page size, including its accessible description.</summary>
public sealed class DiagramLayout
{
    internal DiagramLayout(Picture picture, ImmutableArray<DiagramNode> nodes, ImmutableArray<DiagramArrow> arrows, string summary)
    {
        Picture = picture;
        Nodes = nodes;
        Arrows = arrows;
        Summary = summary;
        Positions = new ReadOnlyDictionary<string, PointD>(
            nodes.ToDictionary(node => node.Variable.Id, node => node.Center, StringComparer.Ordinal));
    }

    /// <summary>Gets the drawing with labels as glyph outlines.</summary>
    public Picture Picture { get; }

    /// <summary>Gets the variables in declaration order, including isolated variables.</summary>
    public ImmutableArray<DiagramNode> Nodes { get; }

    /// <summary>Gets the arrows grouped by cause in declaration order, then by arrow declaration order.</summary>
    public ImmutableArray<DiagramArrow> Arrows { get; }

    /// <summary>Gets the node centers by ordinal ID for reuse with <see cref="DagLayout.WithPositions"/>.</summary>
    public IReadOnlyDictionary<string, PointD> Positions { get; }

    /// <summary>Gets a plain text list of variables, arrows and any highlighted trail.</summary>
    /// <remarks>Backslashes are doubled. Control characters, line separators, direction controls and unpaired surrogates
    /// in IDs and labels appear as Unicode escapes. The original IDs are the keys in <see cref="Positions"/>.</remarks>
    public string Summary { get; }
}
