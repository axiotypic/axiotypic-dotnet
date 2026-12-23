// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Typography
{
    /// <summary>What to do with text that the engine declines or the font lacks.</summary>
    public enum UnsupportedText
    {
        Reject,
        Replace,
    }

    public sealed class TextStyle
    {
        public TextStyle(FontFace face, double size) => throw null!;

        public FontFace Face => throw null!;

        public double Size => throw null!;

        public UnsupportedText UnsupportedText { get; init; }
    }

    public static class TextLayout
    {
        /// <exception cref="TypographyException">The style rejects part of the text.</exception>
        public static TextLine SingleLine(string text, TextStyle style) => throw null!;

        public static bool TrySingleLine(
            string text,
            TextStyle style,
            [NotNullWhen(true)] out TextLine? line,
            out ImmutableArray<TextDiagnostic> diagnostics) => throw null!;
    }

    public sealed class TextLine
    {
        private TextLine() { }

        public string Text => throw null!;

        /// <summary>The distance to the next pen position. It includes trailing spaces.</summary>
        public double Advance => throw null!;

        /// <summary>A positive distance above the baseline.</summary>
        public double Ascent => throw null!;

        /// <summary>A positive distance below the baseline.</summary>
        public double Descent => throw null!;

        /// <summary>The painted extent, or no value for text such as spaces that paints nothing.</summary>
        public TextBounds? InkBounds => throw null!;

        public ImmutableArray<GlyphRun> Runs => throw null!;

        /// <summary>The ranges that show a replacement glyph. Empty unless the style asks for replacement.</summary>
        public ImmutableArray<TextDiagnostic> Diagnostics => throw null!;
    }

    /// <summary>Edges measured from the start of the baseline, with y pointing down.</summary>
    public readonly record struct TextBounds(double Left, double Top, double Right, double Bottom);

    public sealed class GlyphRun
    {
        private GlyphRun() { }

        public FontFace Face => throw null!;

        public double Size => throw null!;

        public ImmutableArray<PositionedGlyph> Glyphs => throw null!;
    }

    /// <summary>One glyph. The origin and offset are logical units from the start of the baseline, with y pointing down.</summary>
    public readonly record struct PositionedGlyph(
        int GlyphId,
        double OriginX,
        double OriginY,
        double OffsetX,
        double OffsetY,
        double Advance);
}

namespace Axiotypic.Typography.Fonts
{
    public static class DejaVuSans
    {
        public static FontFace Regular => throw null!;
    }
}
