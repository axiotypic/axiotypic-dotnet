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

    /// <summary>The edges of the space to reserve for the line. Every line has them, even an empty one.</summary>
    /// <remarks>
    /// <para>
    /// They hold the start of the line, the next pen position, the ascent, the descent and any ink. The width therefore
    /// includes trailing spaces and ink that overhangs either end. The height includes ink above the ascent or below the
    /// descent.
    /// </para>
    /// <para>
    /// The left edge is never to the right of the start of the line. It is negative if ink or a negative
    /// <see cref="Advance"/> goes further left. To put the left edge at x, start the baseline at x minus
    /// <see cref="TextBounds.Left"/>.
    /// </para>
    /// <para>
    /// The edges are always finite. At an extreme size, their distance can be too large for a <see cref="double"/>, and
    /// <see cref="TextBounds.Width"/> or <see cref="TextBounds.Height"/> is then infinite.
    /// </para>
    /// </remarks>
    public TextBounds LayoutBounds
    {
        get
        {
            // A font can move the pen back past the start of the line.
            var pen = new TextBounds(Math.Min(0, Advance), -Ascent, Math.Max(0, Advance), Descent);
            return InkBounds is { } ink
                ? new(
                    Math.Min(pen.Left, ink.Left),
                    Math.Min(pen.Top, ink.Top),
                    Math.Max(pen.Right, ink.Right),
                    Math.Max(pen.Bottom, ink.Bottom))
                : pen;
        }
    }

    /// <summary>The runs from left to right. An empty text has none.</summary>
    public ImmutableArray<GlyphRun> Runs { get; }

    /// <summary>
    /// The ranges with replacement glyphs or unsupported variations, in source order.
    /// </summary>
    public ImmutableArray<TextDiagnostic> Diagnostics { get; }
}
