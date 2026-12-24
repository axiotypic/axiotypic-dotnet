// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Text.Unicode;
using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Layout;

/// <summary>Sets one text on one line. Use an instance once.</summary>
/// <remarks>
/// It splits the text into runs of one script, and shapes the parts of each run that the font can show. Positions stay
/// in whole font units until the end, so that no rounding error grows along the line.
/// </remarks>
internal sealed class LineBuilder(string text, TextStyle style)
{
    private const char Replacement = '\uFFFD';
    private const int MissingGlyph = 0;

    private readonly bool _replaces = style.UnsupportedText == UnsupportedText.Replace;
    private readonly double _scale = style.Size / style.Face.UnitsPerEm;
    private readonly ImmutableArray<TextDiagnostic>.Builder _problems = ImmutableArray.CreateBuilder<TextDiagnostic>();
    private readonly ImmutableArray<GlyphRun>.Builder _runs = ImmutableArray.CreateBuilder<GlyphRun>();

    // The glyphs of the current run.
    private readonly List<ShapedGlyph> _glyphs = [];
    private readonly List<TextRange> _ranges = [];

    // A text can change script at every letter, and a glyph can come back many times, so find each plan and shape once.
    private readonly Dictionary<string, ShapePlan> _plans = [];
    private readonly Dictionary<int, Ink?> _glyphInk = [];
    private readonly ShapeBuffer _buffer = new();
    private long _pen;
    private Ink? _ink;

    /// <summary>Makes the line.</summary>
    /// <exception cref="TypographyException">The library cannot set the text in this style.</exception>
    public TextLine Build()
    {
        CheckSize();
        CheckLineBreaks();
        var source = Read();
        foreach (var run in source.SplitRuns())
        {
            Add(source, run);
        }

        ThrowIfRejected();
        return new(
            text,
            Scale(_pen),
            Scale(style.Face.Ascender),
            Scale(-style.Face.Descender),
            _ink is { } ink ? new(Scale(ink.Left), Scale(0 - ink.Top), Scale(ink.Right), Scale(0 - ink.Bottom)) : null,
            _runs.ToImmutable(),
            _problems.ToImmutable());
    }

    // Below this size, one font unit has fewer correct digits than a double normally holds, or is zero.
    private void CheckSize()
    {
        if (!double.IsNormal(_scale))
        {
            throw new TypographyException(new TextDiagnostic(
                TextDiagnosticCode.LimitExceeded, $"The size {style.Size:R} is too small to place glyphs.", new SourceRange(0, text.Length)));
        }
    }

    private void CheckLineBreaks()
    {
        // The characters that always end a line in UAX #14, https://www.unicode.org/reports/tr14/.
        const string Breaks = "\n\v\f\r\u0085\u2028\u2029";
        for (var i = 0; i < text.Length; i++)
        {
            if (Breaks.Contains(text[i], StringComparison.Ordinal))
            {
                var length = text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                _problems.Add(new(TextDiagnosticCode.LineBreak, "A single line cannot hold a line break.", new SourceRange(i, length)));
                i += length - 1;
            }
        }

        if (_problems.Count > 0)
        {
            throw new TypographyException(_problems.ToImmutable());
        }
    }

    // Reads the text. With replacement, each half of a missing pair becomes U+FFFD, so that every position stays the same.
    private SourceText Read()
    {
        if (SourceText.TryCreate(text, out var source, out var invalid))
        {
            return source;
        }

        var characters = text.ToCharArray();
        for (var i = invalid.Start; i < characters.Length;)
        {
            characters[i] = Replacement;
            if (!_replaces)
            {
                _problems.Add(InvalidText(new(i, 1)));
            }

            var next = Utf16.IndexOfInvalidSubsequence(characters.AsSpan(i + 1));
            i = next < 0 ? characters.Length : i + 1 + next;
        }

        ThrowIfRejected();
        return SourceText.TryCreate(new(characters), out source, out _)
            ? source
            : throw new InvalidOperationException("The repaired text is not valid.");
    }

    private void Add(SourceText source, ScriptRun run)
    {
        var isSupported = run.Script is "Zyyy" or "Latn" or "Grek" or "Cyrl";
        if (!isSupported)
        {
            _problems.Add(new(
                TextDiagnosticCode.UnsupportedScript, $"The library does not lay out the script {run.Script}.", run)
            {
                Faces = [style.Face],
            });
            if (!_replaces)
            {
                return;
            }
        }

        // Shape the clusters between two problems together, because the glyph of a character can depend on the others.
        var mapped = MappedRun.Create(source, run, style.Face.ShapingFont);
        var characters = mapped.Characters;
        var shapedTo = 0;
        for (var first = 0; first < characters.Length;)
        {
            var last = first + 1;
            while (last < characters.Length && characters[last].Cluster == characters[first].Cluster)
            {
                last++;
            }

            var end = last < characters.Length ? characters[last].Cluster : run.Source.End;
            var cluster = new SourceRange(characters[first].Cluster, end - characters[first].Cluster);
            var problem = isSupported ? FindProblem(source, characters.AsSpan()[first..last], cluster) : null;
            if (problem is not null || !isSupported)
            {
                // Shaping can find a problem too, so do it first to keep the problems in the order of the text.
                Shape(mapped, shapedTo, first);
                shapedTo = last;
                if (problem is not null)
                {
                    _problems.Add(problem);
                }

                if (_replaces)
                {
                    var advance = style.Face.GetAdvance(MissingGlyph);
                    Add(new ShapedGlyph(MissingGlyph, cluster.Start, advance, 0, 0), cluster);
                }
            }

            first = last;
        }

        Shape(mapped, shapedTo, characters.Length);
        Finish();
    }

    private TextDiagnostic? FindProblem(SourceText source, ReadOnlySpan<MappedCharacter> cluster, SourceRange range)
    {
        if (!text.AsSpan(range.Start, range.Length).SequenceEqual(source.Text.AsSpan(range.Start, range.Length)))
        {
            return InvalidText(range);
        }

        foreach (var (scalar, _, _) in cluster)
        {
            if (UnicodeLookup.IsRightToLeft(scalar))
            {
                return new(
                    TextDiagnosticCode.UnsupportedScript,
                    $"The library does not lay out text from right to left, as U+{scalar:X4} asks.",
                    range)
                {
                    Faces = [style.Face],
                };
            }

            var glyph = style.Face.GetGlyphId((int)scalar);
            var problem = Rune.IsControl(new(scalar)) ? $"The control character U+{scalar:X4} has no glyph."
                : glyph == MissingGlyph ? $"The font has no glyph for U+{scalar:X4}."
                : UnicodeLookup.IsDefaultIgnorable(scalar) && IsVisible(glyph)
                    ? $"The font has a visible glyph for U+{scalar:X4}, which is invisible in a line."
                : null;
            if (problem is not null)
            {
                return NoGlyph(problem, range);
            }
        }

        return null;
    }

    // Shapes a part of a run and adds its glyphs. Once the text is rejected, only the other problems in it matter.
    private void Shape(MappedRun run, int first, int last)
    {
        if (first == last || IsRejected)
        {
            return;
        }

        var part = run.Slice(first, last);
        var font = style.Face.ShapingFont;
        if (!_plans.TryGetValue(part.Run.Script, out var plan))
        {
            plan = ShapePlanner.Create(font, style, part.Run);
            _plans.Add(part.Run.Script, plan);
        }

        _buffer.Clear();
        part.AddTo(_buffer);
        var glyphs = RunShaper.Shape(font, plan, _buffer);
        var sources = part.GetGlyphSources(_buffer);
        for (var i = 0; i < glyphs.Length; i++)
        {
            // A layout rule of the font can also give the box for a missing character.
            if (glyphs[i].GlyphId == MissingGlyph
                && (i == 0 || glyphs[i - 1].GlyphId != MissingGlyph || sources[i - 1] != sources[i]))
            {
                _problems.Add(NoGlyph("The font has no glyph for these characters together.", sources[i]));
            }

            Add(glyphs[i], sources[i]);
        }
    }

    private void Add(ShapedGlyph glyph, SourceRange source)
    {
        _glyphs.Add(glyph);
        _ranges.Add(new(source.Start, source.Length));
    }

    // Places the glyphs of a run after the ones before it.
    private void Finish()
    {
        if (!IsRejected)
        {
            var start = _pen;
            foreach (var glyph in _glyphs)
            {
                if (InkOf(glyph.GlyphId) is { } ink)
                {
                    _ink = ink.Move(_pen + glyph.OffsetX, glyph.OffsetY).Union(_ink);
                }

                _pen += glyph.Advance;
            }

            var placed = RunShaper.Scale(style, [.. _glyphs], start);
            foreach (var glyph in placed)
            {
                CheckRange(glyph.OriginX + glyph.OffsetX + glyph.OffsetY + glyph.Advance);
            }

            _runs.Add(new(style.Face, style.Size, placed, [.. _ranges]));
        }

        _glyphs.Clear();
        _ranges.Clear();
    }

    private Ink? InkOf(int glyph)
    {
        if (!_glyphInk.TryGetValue(glyph, out var ink))
        {
            ink = Ink.Of(style.Face.GetOutline(glyph));
            _glyphInk.Add(glyph, ink);
        }

        return ink;
    }

    private bool IsVisible(int glyph)
    {
        return style.Face.GetAdvance(glyph) != 0 || InkOf(glyph) is not null;
    }

    private bool IsRejected => !_replaces && _problems.Count > 0;

    private void ThrowIfRejected()
    {
        if (IsRejected)
        {
            throw new TypographyException(_problems.ToImmutable());
        }
    }

    private double Scale(double units)
    {
        return CheckRange(_scale * units);
    }

    private double CheckRange(double length)
    {
        return double.IsFinite(length)
            ? length
            : throw new TypographyException(new TextDiagnostic(
                TextDiagnosticCode.LimitExceeded, $"The line is too large at the size {style.Size:R}.", new SourceRange(0, text.Length)));
    }

    private static TextDiagnostic InvalidText(SourceRange range)
    {
        return new(TextDiagnosticCode.InvalidText, "The text has half of a surrogate pair.", range);
    }

    private TextDiagnostic NoGlyph(string message, SourceRange range)
    {
        return new(TextDiagnosticCode.MissingGlyph, message, range) { Faces = [style.Face] };
    }
}
