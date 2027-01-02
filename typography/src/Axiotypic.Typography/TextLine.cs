// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography;

/// <summary>Immutable text and glyphs on one baseline. The line retains the faces used by its runs.</summary>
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

    /// <summary>The greatest height above the baseline requested by the primary face or a fallback in use.</summary>
    public double Ascent { get; }

    /// <summary>The greatest depth below the baseline requested by the primary face or a fallback in use.</summary>
    public double Descent { get; }

    /// <summary>The edges of what the line paints, or no value for a line that paints nothing, such as one of spaces.</summary>
    public TextBounds? InkBounds { get; }

    /// <summary>The runs from left to right. An empty text has none.</summary>
    public ImmutableArray<GlyphRun> Runs { get; }

    /// <summary>
    /// The ranges with replacement glyphs or unsupported variations, in source order. Each one is a
    /// <see cref="TextDiagnosticSeverity.Warning"/>.
    /// </summary>
    public ImmutableArray<TextDiagnostic> Diagnostics { get; }
}
