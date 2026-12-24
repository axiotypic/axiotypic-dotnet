// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Layout;
using Axiotypic.Typography.Internal.SharpAstro.Otl;

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>Gives the shaper the characters, widths and layout tables of a <see cref="FontFace"/>.</summary>
internal sealed class FaceShapingFont : ShapingFont
{
    private readonly FontFace _face;
    private readonly Lazy<uint> _blankGlyph;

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

        // As in HarfBuzz, this is the space. A few fonts draw something for it.
        _blankGlyph = new(() => face.GetGlyphId(' ') is var space && Ink.Of(face.GetOutline(space)) is null ? (uint)space : 0);
    }

    public override int GlyphCount => _face.GlyphCount;

    public override HorizontalMetrics Metrics { get; }

    public override uint BlankGlyph => _blankGlyph.Value;

    public override uint GetGlyphId(uint scalar)
    {
        return (uint)_face.GetGlyphId((int)scalar);
    }

    public override uint GetPairGlyphId(uint scalar, uint selector)
    {
        return (uint)_face.GetPairGlyphId((int)scalar, (int)selector);
    }
}
