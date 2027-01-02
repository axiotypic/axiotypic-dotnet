// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Tests;

public class PositionedGlyphTests
{
    private static readonly PositionedGlyph s_glyph = new(7, 10, 20, 3, 4, 50);

    [Fact]
    public void TheDrawingPositionIsTheOriginPlusTheOffset()
    {
        Assert.Equal((13, 24), (s_glyph.DrawX, s_glyph.DrawY));

        var unshifted = s_glyph with { OffsetX = 0, OffsetY = 0 };
        Assert.Equal((10, 20), (unshifted.DrawX, unshifted.DrawY));
    }

    [Fact]
    public void GlyphsDrawnAtTheSamePlaceAreEqualOnlyIfTheirPartsAre()
    {
        var other = new PositionedGlyph(7, 13, 24, 0, 0, 50);

        Assert.Equal((s_glyph.DrawX, s_glyph.DrawY), (other.DrawX, other.DrawY));
        Assert.NotEqual(s_glyph, other);
        Assert.Equal(s_glyph, new(7, 10, 20, 3, 4, 50));
    }

    [Fact]
    public void AGlyphComesApartIntoTheSixPartsThatMakeIt()
    {
        var (glyphId, originX, originY, offsetX, offsetY, advance) = s_glyph;

        Assert.Equal((7, 10, 20, 3, 4, 50), (glyphId, originX, originY, offsetX, offsetY, advance));
    }

    [Fact]
    public void TheTextShowsTheDrawingPositionAfterTheParts()
    {
        Assert.Equal(
            "PositionedGlyph { GlyphId = 7, OriginX = 10, OriginY = 20, OffsetX = 3, OffsetY = 4, Advance = 50, "
            + "DrawX = 13, DrawY = 24, IsHidden = False }",
            s_glyph.ToString());
    }
}
