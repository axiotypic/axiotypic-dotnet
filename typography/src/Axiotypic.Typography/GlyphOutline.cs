// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography;

/// <summary>The shape of one glyph, as contours in unscaled font units with y pointing up.</summary>
/// <remarks>Fill it with the nonzero rule. Contours can overlap, and one that runs the other way cuts a hole.</remarks>
public sealed class GlyphOutline
{
    internal static readonly GlyphOutline Empty = new([]);

    internal GlyphOutline(ImmutableArray<OutlineSegment> segments)
    {
        Segments = segments;
    }

    /// <summary>
    /// The steps of every contour, in the order of the font. Each contour starts with a move and ends with a close. A
    /// glyph with no contours, such as a space, has no segments.
    /// </summary>
    public ImmutableArray<OutlineSegment> Segments { get; }
}
