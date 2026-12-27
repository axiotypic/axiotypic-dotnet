// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>
/// One glyph in the units of the page. The origin counts from the start of the baseline, and the offset from the origin.
/// Both have y pointing down.
/// </summary>
/// <param name="GlyphId">The number of the glyph in its font.</param>
/// <param name="OriginX">The pen position.</param>
/// <param name="OriginY">The baseline, which is zero in a single line.</param>
/// <param name="OffsetX">How far to draw the glyph from the pen position.</param>
/// <param name="OffsetY">How far to draw the glyph from the baseline.</param>
/// <param name="Advance">The distance to the next pen position.</param>
public readonly record struct PositionedGlyph(
    int GlyphId,
    double OriginX,
    double OriginY,
    double OffsetX,
    double OffsetY,
    double Advance)
{
    /// <summary>Gets whether the slot preserves a source range without drawing its outline.</summary>
    public bool IsHidden { get; internal init; }
}
