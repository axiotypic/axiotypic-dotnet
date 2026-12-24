// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.SharpAstro.Otl;

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>
/// What the shaper reads from one face: its glyph for each character, its advance widths and its layout tables.
/// An implementation is immutable, so that threads can share it.
/// </summary>
internal abstract class ShapingFont
{
    /// <summary>
    /// Holds the parsed layout tables. A face without GSUB or GPOS passes <see langword="null"/>, and one without GDEF
    /// passes <see cref="GdefTable.Empty"/>.
    /// </summary>
    protected ShapingFont(LayoutTable? substitutions, LayoutTable? positions, GdefTable definitions)
    {
        Gdef = definitions;
        GsubRunner = substitutions is null ? null : new LookupRunner(this, substitutions, isSubstitution: true);
        GposRunner = positions is null ? null : new LookupRunner(this, positions, isSubstitution: false);
    }

    /// <summary>
    /// Gets the glyph definitions: the class of each glyph, and the sets of marks that a lookup can select.
    /// </summary>
    public GdefTable Gdef { get; }

    /// <summary>
    /// Gets the runner for the substitution lookups, or <see langword="null"/> if the face has none.
    /// </summary>
    public LookupRunner? GsubRunner { get; }

    /// <summary>
    /// Gets the runner for the positioning lookups, or <see langword="null"/> if the face has none.
    /// </summary>
    public LookupRunner? GposRunner { get; }

    /// <summary>
    /// Gets the number of glyphs. A lookup can make only glyphs below it.
    /// </summary>
    public abstract int GlyphCount { get; }

    /// <summary>
    /// Gets the advance widths, or <see langword="null"/> if the face has none.
    /// </summary>
    public abstract HorizontalMetrics? Metrics { get; }

    /// <summary>
    /// Gets the glyph that takes the place of a character that draws nothing, or 0 if the face has none that is empty.
    /// Its width does not matter.
    /// </summary>
    public virtual uint BlankGlyph => GetGlyphId(' ');

    /// <summary>
    /// Gets the glyph for a Unicode scalar value, or 0 if the face has none.
    /// </summary>
    public abstract uint GetGlyphId(uint scalar);

    /// <summary>
    /// Gets the glyph for a character with the variation selector after it, or 0 if the face has no entry for the pair.
    /// </summary>
    public virtual uint GetPairGlyphId(uint scalar, uint selector)
    {
        return 0;
    }
}
