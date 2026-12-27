// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>One glyph of a shaped run, in font units with y pointing up.</summary>
/// <param name="GlyphId">The number of the glyph in its font.</param>
/// <param name="Cluster">The start of its cluster in the original text.</param>
/// <param name="Advance">The distance to the next pen position, with kerning.</param>
/// <param name="OffsetX">How far to draw the glyph to the right of the pen position.</param>
/// <param name="OffsetY">How far to draw the glyph above the baseline.</param>
internal readonly record struct ShapedGlyph(int GlyphId, int Cluster, int Advance, int OffsetX, int OffsetY)
{
    public bool IsHidden { get; init; }
}
