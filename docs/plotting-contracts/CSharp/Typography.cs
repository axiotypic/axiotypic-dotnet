// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Typography
{
    /// <summary>An immutable font. Two runs share glyph outlines only when they hold the same instance.</summary>
    public sealed class FontFace
    {
        private FontFace() { }

        public int UnitsPerEm => throw null!;

        /// <summary>Copies the font, so the caller may close the stream.</summary>
        /// <exception cref="TypographyException">The font is damaged, too large or of an unsupported kind.</exception>
        public static FontFace Load(Stream stream) => throw null!;

        public GlyphOutline GetOutline(int glyphId) => throw null!;
    }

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

    /// <summary>Contours in unscaled font units, with y pointing up. A space has no segments.</summary>
    public sealed class GlyphOutline
    {
        private GlyphOutline() { }

        public ImmutableArray<OutlineSegment> Segments => throw null!;
    }

    public enum OutlineSegmentKind
    {
        Move,
        Line,
        Quadratic,
        Cubic,
        Close,
    }

    /// <summary>
    /// One step of a contour. It ends at (<paramref name="X"/>, <paramref name="Y"/>). A quadratic uses the first
    /// control point, and a cubic uses both.
    /// </summary>
    public readonly record struct OutlineSegment(
        OutlineSegmentKind Kind,
        double X,
        double Y,
        double Control1X,
        double Control1Y,
        double Control2X,
        double Control2Y);

    public enum TextDiagnosticCode
    {
        InvalidText,
        MissingGlyph,
        UnsupportedScript,
        UnsupportedFont,
        LimitExceeded,
    }

    /// <summary>One problem with a font or a text. The range counts UTF-16 units of the original text.</summary>
    public sealed class TextDiagnostic
    {
        private TextDiagnostic() { }

        public TextDiagnosticCode Code => throw null!;

        public string Message => throw null!;

        public int Start => throw null!;

        public int Length => throw null!;

        /// <summary>The ISO 15924 code of the script, such as <c>Hebr</c>, where one applies.</summary>
        public string? Script => throw null!;
    }

    public sealed class TypographyException : Exception
    {
        public ImmutableArray<TextDiagnostic> Diagnostics => throw null!;
    }
}

namespace Axiotypic.Typography.Fonts
{
    public static class DejaVuSans
    {
        public static FontFace Regular => throw null!;
    }
}
