// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro.Otl;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// A face that has the characters that a test chooses, and no layout tables. The glyph of a character is its scalar
/// value plus one, so that a test can read the characters back from the glyphs.
/// </summary>
internal sealed class CoverageFont(Func<uint, bool> hasCharacter) : ShapingFont(null, null, GdefTable.Empty)
{
    public override int GlyphCount => 0x11_0000;

    public override HorizontalMetrics? Metrics => null;

    /// <summary>A glyph that no character has, so that a test can see where it is.</summary>
    public override uint BlankGlyph => 0x11_0000;

    public override uint GetGlyphId(uint scalar)
    {
        return hasCharacter(scalar) ? scalar + 1 : 0;
    }

    /// <summary>
    /// Makes a face that has the characters of a text.
    /// </summary>
    public static CoverageFont Of(ReadOnlySpan<char> characters)
    {
        HashSet<uint> scalars = [];
        foreach (var rune in characters.EnumerateRunes())
        {
            scalars.Add((uint)rune.Value);
        }

        return new(scalars.Contains);
    }
}
