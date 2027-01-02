// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Typography;

/// <summary>
/// One glyph in the units of the page. The origin counts from the start of the baseline, and the offset from the origin.
/// Both have y pointing down.
/// </summary>
/// <remarks>
/// Layout makes these values, and <see cref="GlyphRun.Glyphs"/> holds them. Two glyphs are equal if all their properties
/// are equal, including <see cref="IsHidden"/>. The default value is glyph zero at the start of the baseline, with no
/// advance. It is not hidden. <c>System.Text.Json</c> can write a glyph, but reading one throws a
/// <see cref="NotSupportedException"/>.
/// </remarks>
public readonly record struct PositionedGlyph : IJsonOnDeserializing
{
    internal PositionedGlyph(
        int glyphId, double originX, double originY, double offsetX, double offsetY, double advance, bool isHidden)
    {
        GlyphId = glyphId;
        OriginX = originX;
        OriginY = originY;
        OffsetX = offsetX;
        OffsetY = offsetY;
        Advance = advance;
        IsHidden = isHidden;
    }

    /// <summary>Gets the number of the glyph in its font.</summary>
    public int GlyphId { get; }

    /// <summary>Gets the pen position.</summary>
    public double OriginX { get; }

    /// <summary>Gets the baseline, which is zero in a single line.</summary>
    public double OriginY { get; }

    /// <summary>Gets how far to draw the glyph from the pen position.</summary>
    public double OffsetX { get; }

    /// <summary>Gets how far to draw the glyph from the baseline.</summary>
    public double OffsetY { get; }

    /// <summary>Gets the distance to the next pen position.</summary>
    public double Advance { get; }

    /// <summary>Gets whether the slot preserves a source range without drawing its outline.</summary>
    public bool IsHidden { get; }

    // Without this, a read would ignore the JSON and give the default value, because no property can be set.
    void IJsonOnDeserializing.OnDeserializing()
    {
        throw new NotSupportedException("Only layout makes a PositionedGlyph. Read the JSON into a type of your own.");
    }
}
