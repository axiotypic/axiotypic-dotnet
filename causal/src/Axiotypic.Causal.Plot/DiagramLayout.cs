// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Axiotypic.Content;
using Axiotypic.Drawing;

namespace Axiotypic.Causal.Plot;

/// <summary>A diagram at one page size, including its accessible description.</summary>
public sealed class DiagramLayout : IContentSource
{
    internal DiagramLayout(Picture picture, ImmutableArray<DiagramNode> nodes, ImmutableArray<DiagramArrow> arrows,
        ImmutableArray<DiagramArrow> hiddenArrows, string? caption, string summary)
    {
        Picture = picture;
        Nodes = nodes;
        Arrows = arrows;
        HiddenArrows = hiddenArrows;
        Caption = caption;
        Summary = summary;
        Positions = new ReadOnlyDictionary<string, PointD>(
            nodes.ToDictionary(node => node.Variable.Id, node => node.Center, StringComparer.Ordinal));
    }

    /// <summary>Gets the drawing with labels as glyph outlines.</summary>
    public Picture Picture { get; }

    /// <summary>Gets the variables in declaration order, including isolated variables.</summary>
    public ImmutableArray<DiagramNode> Nodes { get; }

    /// <summary>Gets visible arrows grouped by cause in declaration order, then by arrow declaration order.</summary>
    public ImmutableArray<DiagramArrow> Arrows { get; }

    /// <summary>Gets the original routes omitted from the picture by an adjustment check or intervention.</summary>
    public ImmutableArray<DiagramArrow> HiddenArrows { get; }

    /// <summary>Gets the caption explaining which arrows the view hides, or null for the original graph.</summary>
    /// <remarks>An intervention value is escaped as in <see cref="Summary"/>.</remarks>
    public string? Caption { get; }

    /// <summary>Gets the node centers by ordinal ID for reuse with <see cref="DagLayout.WithPositions"/>.</summary>
    public IReadOnlyDictionary<string, PointD> Positions { get; }

    /// <summary>Gets a plain text description of variables, arrows, decisions and the highlighted path.</summary>
    /// <remarks>Backslashes are doubled. Control characters, line separators, direction controls and characters
    /// forbidden in XML appear as Unicode escapes. The original IDs are the keys in <see cref="Positions"/>.</remarks>
    public string Summary { get; }

    /// <summary>Describes the existing picture as an SVG image with its summary and optional caption.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        // Summary already distinguishes literal backslashes from escapes. Only the writer quotes the markup.
        var source = ImageSource.Svg(stream => SvgWriter.Write(Picture, stream,
            new SvgOptions { Title = Caption, Description = Summary }));
        return RichContent.Create(new ImageBlock(Summary, source) { Title = Caption });
    }

    /// <summary>Writes the caption, if any, and the summary as invariant text without writing the picture.</summary>
    public override string ToString()
    {
        // Rendering the blocks directly keeps the image writers out of a text-only program.
        var title = Caption is null ? "" : new ParagraphBlock(Caption).ToString();
        return title + new ParagraphBlock(Summary).ToString();
    }
}
