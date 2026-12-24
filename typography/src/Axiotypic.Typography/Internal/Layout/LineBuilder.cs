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

    // Zyyy is for a run of only shared characters, such as digits.
    private static readonly string[] s_scripts = ["Zyyy", "Latn", "Grek", "Cyrl"];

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
        CheckStyle();
        CheckLineBreaks();
        _buffer.ShareLimits(text.Length);
        var source = Read();
        foreach (var run in source.SplitRuns())
        {
            Add(source, run);
        }

        ThrowIfRejected();
        return new(
            text,
            Scale(_pen),
            // Some fonts store a distance below the baseline as a positive number. HarfBuzz ignores both signs too.
            Scale(Math.Abs(style.Face.Ascender)),
            Scale(Math.Abs(style.Face.Descender)),
            _ink is { } ink ? new(Scale(ink.Left), Scale(0 - ink.Top), Scale(ink.Right), Scale(0 - ink.Bottom)) : null,
            _runs.ToImmutable(),
            _problems.ToImmutable());
    }

    // Finds what is wrong with the style whatever the text, even if there is nothing to shape.
    private void CheckStyle()
    {
        if (ShapePlanner.FindProblem(style) is { } problem)
        {
            throw new TypographyException(new TextDiagnostic(problem.Code, problem.Message, new SourceRange(0, text.Length)));
        }

        // Below this size, one font unit has fewer correct digits than a double normally holds, or is zero.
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
        if (!s_scripts.Contains(run.Script))
        {
            AddUnsupported(source, run);
            return;
        }

        // Shape the clusters between two problems together, because the glyph of a character can depend on the others.
        var mapped = MappedRun.Create(source, run, style.Face.ShapingFont);
        var characters = mapped.Characters;

        // Check the features first, because the text can have no part to shape. They do not matter for a run of only
        // characters whose script or direction the library lacks, such as an Arabic question mark.
        if (_replaces && !characters.All(character => UnicodeLookup.IsRightToLeft(character.Scalar)
            || UnicodeLookup.IsForOtherScripts(character.Scalar, s_scripts, out _)))
        {
            _ = PlanFor(run);
        }

        var shapedTo = 0;
        for (var first = 0; first < characters.Length;)
        {
            var cluster = ClusterAt(mapped, first, out var last);
            if (FindProblem(source, characters.AsSpan()[first..last], cluster) is { } problem)
            {
                // Shaping can find a problem too, so do it first to keep the problems in the order of the text.
                Shape(mapped, shapedTo, first);
                shapedTo = last;
                Replace(cluster, problem);
            }

            first = last;
        }

        Shape(mapped, shapedTo, characters.Length);
        Finish();
    }

    // Lists a run in a script that the library lacks. With replacement, each cluster gets a box.
    private void AddUnsupported(SourceText source, ScriptRun run)
    {
        if (!_replaces)
        {
            AddProblem(run.Source.Start, run.Source.End);
            return;
        }

        // Half of a pair can join the run. It has a problem of its own, which splits the one of the script.
        var mapped = MappedRun.Create(source, run, style.Face.ShapingFont);
        var start = run.Source.Start;
        for (var first = 0; first < mapped.Characters.Length;)
        {
            var cluster = ClusterAt(mapped, first, out first);
            if (IsRepaired(source, cluster))
            {
                AddProblem(start, cluster.Start);
                _problems.Add(InvalidText(cluster));
                start = cluster.End;
            }

            AddBox(cluster);
        }

        AddProblem(start, run.Source.End);
        Finish();

        void AddProblem(int from, int to)
        {
            if (from < to)
            {
                _problems.Add(UnsupportedScript(
                    $"The library does not lay out the script {run.Script}.", new(from, to - from), run.Script));
            }
        }
    }

    // Gets the original text of the cluster that starts at a character, and the character after it.
    private static SourceRange ClusterAt(MappedRun run, int first, out int last)
    {
        var characters = run.Characters;
        var start = characters[first].Cluster;
        last = first + 1;
        while (last < characters.Length && characters[last].Cluster == start)
        {
            last++;
        }

        return new(start, (last < characters.Length ? characters[last].Cluster : run.Run.Source.End) - start);
    }

    // Lists the problem of a cluster, and shows one box for the cluster if the style asks for it.
    private void Replace(SourceRange cluster, TextDiagnostic problem)
    {
        _problems.Add(problem);
        if (_replaces)
        {
            AddBox(cluster);
        }
    }

    private void AddBox(SourceRange cluster)
    {
        Add(new ShapedGlyph(MissingGlyph, cluster.Start, style.Face.GetAdvance(MissingGlyph), 0, 0), cluster);
    }

    private bool IsRepaired(SourceText source, SourceRange range)
    {
        return !text.AsSpan(range.Start, range.Length).SequenceEqual(source.Text.AsSpan(range.Start, range.Length));
    }

    private TextDiagnostic? FindProblem(SourceText source, ReadOnlySpan<MappedCharacter> cluster, SourceRange range)
    {
        if (IsRepaired(source, range))
        {
            return InvalidText(range);
        }

        foreach (var (scalar, _, _) in cluster)
        {
            if (UnicodeLookup.IsRightToLeft(scalar))
            {
                return UnsupportedScript(
                    $"The library does not lay out text from right to left, as U+{scalar:X4} asks.",
                    range,
                    UnicodeLookup.UsesArabic(scalar) ? "Arab" : null);
            }

            // A mark joins the run of its letter, whatever its own script is.
            if (UnicodeLookup.IsForOtherScripts(scalar, s_scripts, out var script))
            {
                return UnsupportedScript($"The library does not lay out the script of U+{scalar:X4}.", range, script);
            }

            // The shaper hides these, whatever the font has for them. A selector asks for a form that the font may lack.
            if (UnicodeLookup.IsDefaultIgnorable(scalar) && !UnicodeLookup.IsVariationSelector(scalar))
            {
                continue;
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
        var plan = PlanFor(run.Run);
        _buffer.Clear();
        part.AddTo(_buffer);
        var glyphs = RunShaper.Shape(font, plan, _buffer);
        var sources = part.GetGlyphSources(_buffer);
        var character = 0;
        for (var i = 0; i < glyphs.Length;)
        {
            var next = i + 1;
            while (next < glyphs.Length && sources[next] == sources[i])
            {
                next++;
            }

            // A layout rule of the font can also give the box for a missing character, perhaps only for a mark.
            var cluster = glyphs[i..next];
            var isInvisible = IsInvisible(part.Characters, ref character, sources[i].End);
            if (cluster.Any(glyph => glyph.GlyphId == MissingGlyph))
            {
                Replace(sources[i], NoGlyph("The font has no glyph for these characters together.", sources[i]));
            }
            else if (isInvisible && cluster.Any(glyph => glyph.Advance != 0 || InkOf(glyph.GlyphId) is not null))
            {
                // The shaper hides the glyph of the character, unless a rule of the font replaced it with another one.
                Replace(sources[i], NoGlyph("The font shows characters that are invisible in a line.", sources[i]));
            }
            else
            {
                foreach (var glyph in cluster)
                {
                    Add(glyph, sources[i]);
                }
            }

            i = next;
        }

        // A rule can remove glyphs. The range of a glyph that is left covers their text. If none is left, the text is lost.
        for (var i = 0; glyphs.IsEmpty && i < part.Characters.Length;)
        {
            var start = i;
            var cluster = ClusterAt(part, start, out i);
            var characters = part.Characters[start..i];
            if (characters.All(character => UnicodeLookup.IsDefaultIgnorable(character.Scalar))
                && FindBlank(characters[0].Scalar) is { } blank)
            {
                // Nothing visible is lost. Keep a glyph for the range.
                Add(new ShapedGlyph(blank, cluster.Start, 0, 0, 0), cluster);
            }
            else
            {
                Replace(cluster, NoGlyph("The font removes every glyph for these characters.", cluster));
            }
        }
    }

    // Finds a glyph that draws nothing: the space, or in a font without one the glyph of an invisible character itself.
    private int? FindBlank(uint invisible)
    {
        var blank = (int)style.Face.ShapingFont.BlankGlyph;
        blank = blank == MissingGlyph ? style.Face.GetGlyphId((int)invisible) : blank;
        return blank != MissingGlyph && InkOf(blank) is null ? blank : null;
    }

    // Gets whether a line shows nothing for the characters up to a position, and moves on to the ones after it.
    private static bool IsInvisible(ImmutableArray<MappedCharacter> characters, ref int next, int end)
    {
        var isInvisible = true;
        for (; next < characters.Length && characters[next].Cluster < end; next++)
        {
            isInvisible &= UnicodeLookup.IsDefaultIgnorable(characters[next].Scalar);
        }

        return isInvisible;
    }

    private ShapePlan PlanFor(ScriptRun run)
    {
        if (!_plans.TryGetValue(run.Script, out var plan))
        {
            plan = ShapePlanner.Create(style.Face.ShapingFont, style, run);
            _plans.Add(run.Script, plan);
        }

        return plan;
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
                // The pen after the glyph is the next origin, or the advance of the line.
                _ = CheckRange(glyph.OriginX + glyph.OffsetX);
                _ = CheckRange(glyph.OriginX);
                _ = CheckRange(glyph.OffsetX);
                _ = CheckRange(glyph.OffsetY);
                _ = CheckRange(glyph.Advance);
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

    private TextDiagnostic UnsupportedScript(string message, SourceRange range, string? script)
    {
        return new(TextDiagnosticCode.UnsupportedScript, message, range) { Script = script, Faces = [style.Face] };
    }

    private TextDiagnostic NoGlyph(string message, SourceRange range)
    {
        return new(TextDiagnosticCode.MissingGlyph, message, range) { Faces = [style.Face] };
    }
}
