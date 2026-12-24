// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>Turns the characters of one run into placed glyphs.</summary>
internal static class RunShaper
{
    /// <summary>Shapes a run with the font, the language and the features of a style.</summary>
    /// <param name="style">The style.</param>
    /// <param name="run">The part of the text, and its script.</param>
    /// <param name="buffer">
    /// The characters of the run and their direction, usually from <see cref="MappedRun.AddTo"/>. Afterwards it holds the
    /// glyphs, for <see cref="MappedRun.GetGlyphSources"/>.
    /// </param>
    /// <returns>The glyphs in the order to draw them, from left to right.</returns>
    /// <exception cref="TypographyException">
    /// The diagnostic tells the reasons apart. The library does not support the script, the language, a feature or a lookup
    /// of the font, the font is damaged, or it asks for too much work. A lookup that does not match is not an error.
    /// </exception>
    public static ImmutableArray<ShapedGlyph> Shape(TextStyle style, ScriptRun run, ShapeBuffer buffer)
    {
        var font = style.Face.ShapingFont;
        return Shape(font, ShapePlanner.Create(font, style, run), buffer);
    }

    /// <summary>Shapes a run with a plan that <see cref="ShapePlanner"/> made for its script.</summary>
    /// <exception cref="TypographyException">
    /// The font is damaged, needs a lookup that the library lacks, or asks for too much work.
    /// </exception>
    public static ImmutableArray<ShapedGlyph> Shape(FaceShapingFont font, ShapePlan plan, ShapeBuffer buffer)
    {
        Shaper.Shape(font, plan, buffer);

        var glyphs = ImmutableArray.CreateBuilder<ShapedGlyph>(buffer.Length);
        for (var i = 0; i < buffer.Length; i++)
        {
            var glyph = buffer.GlyphIds[i];
            // The buffer has only the changes, so they start from the width of the glyph that the lookups left.
            glyphs.Add(new(
                (int)glyph,
                buffer.Clusters[i],
                font.Metrics.GetAdvanceWidth(glyph) + buffer.XAdvanceDeltas[i],
                buffer.XOffsets[i],
                buffer.YOffsets[i]));
        }

        return glyphs.MoveToImmutable();
    }

    /// <summary>Puts the glyphs of a run in the units of the page.</summary>
    /// <remarks>
    /// The pen position is a sum of whole font units, and each number is scaled once. Adding scaled advances instead would
    /// also add their rounding errors.
    /// </remarks>
    /// <param name="scale">The length of a font unit on the page.</param>
    /// <param name="glyphs">The glyphs, from left to right.</param>
    /// <param name="pen">The advance of the glyphs before the run that have the same font, in font units.</param>
    /// <param name="offset">The advance of the other glyphs before the run, on the page.</param>
    public static ImmutableArray<PositionedGlyph> Scale(
        double scale, ImmutableArray<ShapedGlyph> glyphs, long pen = 0, double offset = 0)
    {
        var positioned = ImmutableArray.CreateBuilder<PositionedGlyph>(glyphs.Length);
        foreach (var glyph in glyphs)
        {
            positioned.Add(new(
                glyph.GlyphId, offset + (scale * pen), 0, scale * glyph.OffsetX, scale * -glyph.OffsetY, scale * glyph.Advance));
            pen += glyph.Advance;
        }

        return positioned.MoveToImmutable();
    }
}
