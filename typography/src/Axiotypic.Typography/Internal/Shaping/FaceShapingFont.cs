// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.SharpAstro.Otl;

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>Gives the shaper the characters, widths and layout tables of a <see cref="FontFace"/>.</summary>
internal sealed class FaceShapingFont : ShapingFont
{
    private readonly FontFace _face;

    /// <summary>Reads the layout tables of a font.</summary>
    /// <exception cref="TypographyException">A layout table is damaged or of an unsupported version.</exception>
    public FaceShapingFont(FontFace face)
        : base(
            face.GetTable("GSUB") is { } substitutions ? LayoutTable.Parse(substitutions, extensionLookupType: 7, maxLookupType: 8) : null,
            face.GetTable("GPOS") is { } positions ? LayoutTable.Parse(positions, extensionLookupType: 9, maxLookupType: 9) : null,
            face.GetTable("GDEF") is { } definitions ? GdefTable.Parse(definitions.Span) : GdefTable.Empty)
    {
        _face = face;
        var advances = new ushort[face.GlyphCount];
        for (var glyph = 0; glyph < advances.Length; glyph++)
        {
            advances[glyph] = (ushort)face.GetAdvance(glyph);
        }

        Metrics = new(advances);
    }

    public override int GlyphCount => _face.GlyphCount;

    public uint Variant(uint scalar, uint selector) => _face.Variant(scalar, selector);

    public override HorizontalMetrics Metrics { get; }

    public override uint GetGlyphId(uint scalar)
    {
        return (uint)_face.GetGlyphId((int)scalar);
    }
}
