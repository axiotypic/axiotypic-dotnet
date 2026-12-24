// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography;

/// <summary>A text as placed glyphs on one baseline. It is immutable, and it keeps its font in use.</summary>
/// <remarks>Lengths are in the units of the page, the same as the size of the style.</remarks>
public sealed class TextLine
{
    internal TextLine(
        string text,
        double advance,
        double ascent,
        double descent,
        TextBounds? inkBounds,
        ImmutableArray<GlyphRun> runs,
        ImmutableArray<TextDiagnostic> diagnostics)
    {
        Text = text;
        Advance = advance;
        Ascent = ascent;
        Descent = descent;
        InkBounds = inkBounds;
        Runs = runs;
        Diagnostics = diagnostics;
    }

    /// <summary>The original text.</summary>
    public string Text { get; }

    /// <summary>The distance from the start of the line to the next pen position. It includes trailing spaces.</summary>
    public double Advance { get; }

    /// <summary>The height above the baseline that the font asks for, as a positive distance.</summary>
    public double Ascent { get; }

    /// <summary>The depth below the baseline that the font asks for, as a positive distance.</summary>
    public double Descent { get; }

    /// <summary>The edges of what the line paints, or no value for a line that paints nothing, such as one of spaces.</summary>
    public TextBounds? InkBounds { get; }

    /// <summary>The runs from left to right. An empty text has none.</summary>
    public ImmutableArray<GlyphRun> Runs { get; }

    /// <summary>
    /// The ranges that show a replacement glyph, in the order of the text. Empty unless the style asks for
    /// <see cref="UnsupportedText.Replace"/>.
    /// </summary>
    public ImmutableArray<TextDiagnostic> Diagnostics { get; }
}
