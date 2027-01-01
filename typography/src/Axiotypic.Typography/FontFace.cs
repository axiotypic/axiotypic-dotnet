// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.Layout;
using Axiotypic.Typography.Internal.Shaping;

namespace Axiotypic.Typography;

/// <summary>
/// An immutable font supplied by the caller. Any number of threads can use it at once.
/// </summary>
/// <remarks>
/// The library reads static TrueType fonts. It refuses collections, web fonts, variable fonts, color fonts and fonts
/// with CFF outlines. Load only fonts that you trust.
/// </remarks>
public sealed class FontFace
{
    private readonly FontTables _tables;
    private readonly CharacterMap _characters;
    private readonly OutlineReader _outlines;

    // The table can end with glyphs that have a side bearing of their own and share the last advance width.
    private readonly int _advanceCount;

    private readonly Lazy<FaceShapingFont> _shapingFont;

    // Collisions evict only a derived measurement. Lines never retain a cache entry.
    private readonly InkEntry?[] _ink;
    private sealed record InkEntry(int Id, Ink? Bounds);

    private FontFace(byte[] data, FontLimits limits)
    {
        _tables = new FontTables(data, limits);

        var head = _tables.Read("head");
        UnitsPerEm = head.UInt16(18);
        if (UnitsPerEm is < 16 or > 16_384)
        {
            throw head.Damaged($"gives {UnitsPerEm} units per em, outside 16 to 16,384");
        }

        GlyphCount = _tables.Read("maxp").UInt16(4);
        if (GlyphCount == 0)
        {
            throw _tables.Read("maxp").Damaged("gives no glyphs");
        }

        var hhea = _tables.Read("hhea");
        Ascender = hhea.Int16(4);
        Descender = hhea.Int16(6);
        LineGap = hhea.Int16(8);
        _advanceCount = hhea.UInt16(34);
        if (_advanceCount == 0 || _advanceCount > GlyphCount)
        {
            throw hhea.Damaged($"gives {_advanceCount} advance widths for {GlyphCount} glyphs");
        }

        _tables.Read("hmtx").Require((4 * _advanceCount) + (2 * (GlyphCount - _advanceCount)));
        _characters = new CharacterMap(_tables, GlyphCount);
        _ink = new InkEntry[Math.Min(limits.InkSlots, GlyphCount)];
        _outlines = new OutlineReader(_tables, limits, GlyphCount, _advanceCount);
        _shapingFont = new(() => new FaceShapingFont(this));
    }

    /// <summary>The size of the font's design grid. Divide a length in font units by it to get a share of the em size.</summary>
    public int UnitsPerEm { get; }

    /// <summary>The number of glyphs, which is at least one. Their IDs run from zero to <c>GlyphCount - 1</c>.</summary>
    /// <remarks>
    /// <see cref="GetOutline"/> accepts every ID in this range. Glyph zero is the one that the font shows for a missing
    /// character.
    /// </remarks>
    public int GlyphCount { get; }

    /// <summary>The height above the baseline that a line needs, in font units.</summary>
    internal int Ascender { get; }

    /// <summary>The lowest position that a line needs, in font units. It is negative below the baseline.</summary>
    internal int Descender { get; }

    /// <summary>The space that the font suggests between two lines, in font units.</summary>
    internal int LineGap { get; }

    /// <summary>
    /// The font as the shaper reads it. The first use reads the layout tables, so a font with a damaged one still loads.
    /// </summary>
    /// <exception cref="TypographyException">A layout table is damaged or of an unsupported version.</exception>
    internal FaceShapingFont ShapingFont => _shapingFont.Value;

    /// <summary>Reads a font from the current position of a stream to its end.</summary>
    /// <remarks>
    /// The font copies the bytes, so the caller may close or change the stream afterward. Loading checks the table
    /// directory, metrics and character map. The first layout reads the layout tables. <see cref="GetOutline"/>
    /// checks each glyph as it reads it.
    /// An error from reading the stream, such as an <see cref="IOException"/>, reaches the caller unchanged.
    /// </remarks>
    /// <param name="stream">The font file. The method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="stream"/> cannot be read: <see cref="Stream.CanRead"/> is <see langword="false"/>, as it is for a
    /// closed stream.
    /// </exception>
    /// <exception cref="TypographyException">The font is damaged, too large or of an unsupported kind.</exception>
    public static FontFace Load(Stream stream)
    {
        return Load(stream, FontLimits.Default);
    }

    /// <summary>Reads a font with chosen limits, so that a test can reach them.</summary>
    internal static FontFace Load(Stream stream, FontLimits limits)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // Check before the length, so that every unreadable stream gives the same error.
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream cannot be read. It is closed or does not support reading.", nameof(stream));
        }

        return new FontFace(FontData.Read(stream, limits.Bytes), limits);
    }

    /// <summary>Reads the shape of a glyph in unscaled font units, with y pointing up.</summary>
    /// <param name="glyphId">The number of the glyph in this font, from zero to <c>GlyphCount - 1</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="glyphId"/> is negative, or is <see cref="GlyphCount"/> or more.
    /// </exception>
    /// <exception cref="TypographyException">The glyph is damaged or too complex.</exception>
    public GlyphOutline GetOutline(int glyphId)
    {
        CheckGlyph(glyphId);
        return _outlines.Read(glyphId);
    }

    /// <summary>Finds the glyph that this font's character map gives for one Unicode scalar value.</summary>
    /// <remarks>
    /// This looks up one scalar in one face, to inspect a font. It does not shape text, form ligatures, apply variation
    /// sequences, check that layout supports the script or try another face. To set text, call <see cref="TextLayout"/>.
    /// Then draw each <see cref="GlyphRun"/> with its own glyph IDs and <see cref="GlyphRun.Face"/>.
    /// </remarks>
    /// <param name="scalar">The character to find, which can be above U+FFFF.</param>
    /// <param name="glyphId">
    /// The number of the glyph in this font, or zero if the method returns <see langword="false"/>. Glyph zero is the one
    /// that the font shows for a missing character.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the map gives the scalar a glyph other than zero that the font has. Otherwise,
    /// <see langword="false"/>.
    /// </returns>
    public bool TryGetGlyphId(Rune scalar, out int glyphId)
    {
        glyphId = GetGlyphId(scalar.Value);
        return glyphId != 0;
    }

    /// <summary>Gets the distance from a glyph to the next pen position, in font units.</summary>
    /// <remarks>
    /// This is always the glyph's own width. A composite can take its metrics from a component. As in HarfBuzz, that
    /// changes where its outline starts and not its width.
    /// </remarks>
    internal int GetAdvance(int glyphId)
    {
        CheckGlyph(glyphId);
        return _tables.Read("hmtx").UInt16(4 * Math.Min(glyphId, _advanceCount - 1));
    }

    /// <summary>Reads the explicit widths once for the shaper. The last can serve several glyphs.</summary>
    internal HorizontalMetrics ReadHorizontalMetrics() => new(_tables.Read("hmtx"), _advanceCount);

    /// <summary>Gets the edges of a glyph, or no value if it paints nothing. The face keeps the answer, but not an error.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The font has no glyph with this number.</exception>
    /// <exception cref="TypographyException">The glyph is damaged or too complex.</exception>
    internal Ink? GetInk(int glyphId)
    {
        CheckGlyph(glyphId);
        ref var slot = ref _ink[glyphId % _ink.Length];
        if (Volatile.Read(ref slot) is { } cached && cached.Id == glyphId)
        {
            return cached.Bounds;
        }

        var ink = Ink.Of(GetOutline(glyphId));
        Volatile.Write(ref slot, new InkEntry(glyphId, ink));
        return ink;
    }

    internal uint Variant(uint scalar, uint selector) => _characters.Variant(scalar, selector);

    /// <summary>Gets the glyph for a Unicode scalar value, or zero if the font has none.</summary>
    internal int GetGlyphId(int scalar)
    {
        return _characters.GetGlyphId(scalar);
    }

    /// <summary>Gets the bytes of a table, such as GSUB, or no value if the font does not have it.</summary>
    internal ReadOnlyMemory<byte>? GetTable(string tag)
    {
        return _tables.Find(tag);
    }

    private void CheckGlyph(int glyphId)
    {
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            throw new ArgumentOutOfRangeException(nameof(glyphId), glyphId, $"The font has {GlyphCount} glyphs.");
        }
    }
}
