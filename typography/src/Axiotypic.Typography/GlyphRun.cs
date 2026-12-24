// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography;

/// <summary>A part of a line in one font, size and script. It is immutable.</summary>
public sealed class GlyphRun
{
    internal GlyphRun(FontFace face, double size, ImmutableArray<PositionedGlyph> glyphs, ImmutableArray<TextRange> textRanges)
    {
        Face = face;
        Size = size;
        Glyphs = glyphs;
        TextRanges = textRanges;
    }

    /// <summary>The font that the glyph IDs belong to.</summary>
    public FontFace Face { get; }

    /// <summary>The em size, in the units of the page.</summary>
    public double Size { get; }

    /// <summary>The glyphs in the order to draw them, from left to right.</summary>
    public ImmutableArray<PositionedGlyph> Glyphs { get; }

    /// <summary>The part of the original text that each glyph shows, at the same index as in <see cref="Glyphs"/>.</summary>
    /// <remarks>
    /// A ligature has the range of all its letters. Glyphs that show the same characters, such as a letter and its
    /// accent, have the same range. If a rule of the font removes a glyph, the range of the glyph before it takes in its
    /// text. If there is none before it, or only the box of a replacement, the range of the next glyph does.
    /// A character that draws nothing, such as a joiner or a soft hyphen, has the glyph of a space with no advance.
    /// If the space of the font is missing or draws something, the character has no glyph, as if a rule had removed it.
    /// </remarks>
    public ImmutableArray<TextRange> TextRanges { get; }
}
