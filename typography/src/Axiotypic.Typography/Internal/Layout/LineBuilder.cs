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
/// It splits the text into runs of one script, finds a font for each cluster, and shapes together the clusters that are
/// side by side in one font. Advances stay in whole font units, so that no rounding error grows along the line.
/// </remarks>
internal sealed class LineBuilder(string text, TextStyle style)
{
    private const char Replacement = '\uFFFD';
    private const int MissingGlyph = 0;

    // Zyyy is for a run of only shared characters, such as digits.
    private static readonly string[] s_scripts = ["Zyyy", "Latn", "Grek", "Cyrl"];

    private readonly bool _replaces = style.UnsupportedText == UnsupportedText.Replace;

    // The fonts in the order to try them. The first one also supplies the box for a character that none has.
    private readonly LineFace[] _faces = [.. style.Faces.Select((face, index) => new LineFace(face, style.Size, index))];
    private readonly ImmutableArray<TextDiagnostic>.Builder _problems = ImmutableArray.CreateBuilder<TextDiagnostic>();
    private readonly ImmutableArray<GlyphRun>.Builder _runs = ImmutableArray.CreateBuilder<GlyphRun>();

    // The glyphs of the current run, and their font.
    private readonly List<ShapedGlyph> _glyphs = [];
    private readonly List<TextRange> _ranges = [];
    private LineFace? _face;

    private readonly ShapeBuffer _buffer = new();
    private double _ascent;
    private double _descent;
    private Ink? _ink; // On the page

    /// <summary>Makes the line.</summary>
    /// <exception cref="TypographyException">The library cannot set the text in this style.</exception>
    public TextLine Build()
    {
        CheckStyle();
        CheckLineBreaks();
        IncludeHeights(_faces[0]);
        _buffer.ShareLimits(text.Length);
        var source = Read();
        foreach (var run in source.SplitRuns())
        {
            Add(source, run);
        }

        ThrowIfRejected();
        return new(
            text,
            CheckRange(PenBeside(null)),
            _ascent,
            _descent,
            _ink is { } ink ? new(CheckRange(ink.Left), CheckRange(0 - ink.Top), CheckRange(ink.Right), CheckRange(0 - ink.Bottom)) : null,
            _runs.ToImmutable(),
            // A form that no font has is found before the text around it is shaped.
            [.. _problems.OrderBy(problem => problem.Start)]);
    }

    // Finds what is wrong with the style whatever the text, even if there is nothing to shape.
    private void CheckStyle()
    {
        if (ShapePlanner.FindProblem(style) is { } problem)
        {
            throw new TypographyException(new TextDiagnostic(problem.Code, problem.Message, new SourceRange(0, text.Length)));
        }

        // Below this size, one font unit has fewer correct digits than a double normally holds, or is zero.
        if (!_faces.All(face => double.IsNormal(face.Scale)))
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
        foreach (var face in _faces)
        {
            face.Start(source, run);
        }

        if (!s_scripts.Contains(run.Script))
        {
            AddUnsupported(source, run);
            return;
        }

        var mapped = _faces[0].Mapped;

        // Check the features first, because the text can have no part to shape. They do not matter for a run of only
        // characters whose script or direction the library lacks, such as an Arabic question mark.
        if (_replaces && !mapped.Characters.All(character => UnicodeLookup.IsRightToLeft(character.Scalar)
            || UnicodeLookup.IsForOtherScripts(character.Scalar, s_scripts, out _)))
        {
            _ = _faces[0].PlanFor(style, run);
        }

        // Shape the clusters between two problems together if they have one font, because the glyph of a character can
        // depend on the others. These are the clusters that wait, as places in the form of the text for their font.
        var current = FirstFace(mapped);
        var waiting = 0..0;
        for (var first = 0; first < mapped.Characters.Length;)
        {
            var cluster = ClusterAt(mapped, first, out var last);
            var problem = FindProblem(source, mapped.Characters.AsSpan()[first..last], cluster);
            var needsNoChoice = problem is null && IsPlain(mapped.Characters, first, last);
            var face = problem is not null ? null
                : needsNoChoice ? _faces[0]
                : ChooseFace(cluster, EndWithMarks(mapped, first, last), current);
            if (face is null)
            {
                // Shaping can find a problem too, so do it first to keep the problems in the order of the text.
                Flush();
                Replace(cluster, problem ?? Missing(cluster));
            }
            else
            {
                if (face != current)
                {
                    Flush();
                    current = face;
                }

                var characters = needsNoChoice ? first..last : face.ClusterFrom(cluster.Start);
                if (!needsNoChoice && face.FindUnmetSelector(face.Mapped.Characters.AsSpan()[characters]) is { } unmet)
                {
                    if (!_replaces)
                    {
                        Flush();
                    }

                    _problems.Add(new(
                        TextDiagnosticCode.UnsupportedPresentation,
                        $"No font of the style has the form of U+{unmet.Scalar:X4} that U+{unmet.Selector:X4} asks for.",
                        cluster)
                    {
                        Faces = style.Faces,
                    });
                }

                waiting = (waiting.Equals(0..0) ? characters.Start : waiting.Start)..characters.End;
            }

            first = last;
        }

        Flush();
        Finish();

        void Flush()
        {
            if (!waiting.Equals(0..0))
            {
                Shape(current, run, waiting.Start.Value, waiting.End.Value);
                waiting = 0..0;
            }
        }
    }

    // Gets whether a cluster is one character that the first font has, with no invisible character after it. The first font
    // then sets it, and nothing else needs to be known. Most text is like this.
    private bool IsPlain(ImmutableArray<MappedCharacter> characters, int first, int last)
    {
        return last == first + 1
            && !UnicodeLookup.IsDefaultIgnorable(characters[first].Scalar)
            && _faces[0].Face.GetGlyphId((int)characters[first].Scalar) != 0
            && (last == characters.Length || !UnicodeLookup.IsDefaultIgnorable(characters[last].Scalar));
    }

    // Gets the font for the invisible characters that a run starts with. They have no text before them, so they go with the
    // text after them.
    private LineFace FirstFace(MappedRun mapped)
    {
        for (var first = 0; _faces.Length > 1 && first < mapped.Characters.Length;)
        {
            var isInvisible = UnicodeLookup.IsDefaultIgnorable(mapped.Characters[first].Scalar);
            if (!isInvisible && first == 0)
            {
                break;
            }

            var cluster = ClusterAt(mapped, first, out first);
            if (!isInvisible)
            {
                return ChooseFace(cluster, cluster.End, _faces[0]) ?? _faces[0];
            }
        }

        return _faces[0];
    }

    // Gets where the text of a letter ends if its marks can follow an invisible character, such as a non-joiner. That
    // character starts a cluster of its own, but the marks still belong on the letter.
    private int EndWithMarks(MappedRun mapped, int first, int last)
    {
        var characters = mapped.Characters;
        var end = last;
        if (_faces.Length > 1 && !UnicodeLookup.IsDefaultIgnorable(characters[first].Scalar))
        {
            for (var i = last; i < characters.Length && UnicodeLookup.IsDefaultIgnorable(characters[i].Scalar);)
            {
                var start = i;
                _ = ClusterAt(mapped, start, out i);
                foreach (var character in characters.AsSpan()[start..i])
                {
                    end = UnicodeLookup.IsDefaultIgnorable(character.Scalar) ? end : i;
                }
            }
        }

        return end < characters.Length ? characters[end].Cluster : mapped.Run.Source.End;
    }

    // Chooses the font for a cluster. It takes one that also has the text up to a later end if it can. Gives no font if
    // none has the cluster.
    private LineFace? ChooseFace(SourceRange cluster, int end, LineFace current)
    {
        return FindFace(cluster, end, current) ?? (end > cluster.End ? FindFace(cluster, cluster.End, current) : null);
    }

    // Finds the first font that has all the text from a cluster to an end, and prefers one with the form that a variation
    // selector in the cluster asks for. It tries each font at most once.
    private LineFace? FindFace(SourceRange cluster, int end, LineFace current)
    {
        // Text that starts with an invisible character, such as a joiner, goes with the text before it if it can.
        var start = _faces[0].Mapped.Characters[_faces[0].ClusterFrom(cluster.Start).Start].Scalar;
        var prefersCurrent = UnicodeLookup.IsDefaultIgnorable(start);
        LineFace? withOtherForm = null;
        for (var i = prefersCurrent ? -1 : 0; i < _faces.Length; i++)
        {
            var face = i < 0 ? current : _faces[i];
            if (i >= 0 && prefersCurrent && face == current)
            {
                continue;
            }

            var characters = face.Mapped.Characters.AsSpan()[face.ClusterFrom(cluster.Start)];
            if (face.FindMissing(characters) is null
                && (end == cluster.End || face.FindMissing(face.CharactersTo(cluster.Start, end)) is null))
            {
                if (face.FindUnmetSelector(characters) is null)
                {
                    return face;
                }

                withOtherForm ??= face;
            }
        }

        return withOtherForm;
    }

    // Describes a cluster that no font has.
    private TextDiagnostic Missing(SourceRange cluster)
    {
        var characters = _faces[0].Mapped.Characters.AsSpan()[_faces[0].ClusterFrom(cluster.Start)];
        var scalar = _faces[0].FindMissing(characters);
        return NoGlyph(
            _faces.Length == 1 ? $"The font has no glyph for U+{scalar:X4}."
                : characters.Length == 1 ? $"None of the {_faces.Length} fonts has a glyph for U+{scalar:X4}."
                : $"None of the {_faces.Length} fonts has a glyph for U+{scalar:X4} and for the characters that belong with it.",
            cluster,
            _faces[^1]);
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
        var mapped = _faces[0].Mapped;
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
        Add(_faces[0], new ShapedGlyph(MissingGlyph, cluster.Start, style.Face.GetAdvance(MissingGlyph), 0, 0), cluster);
    }

    private bool IsRepaired(SourceText source, SourceRange range)
    {
        return !text.AsSpan(range.Start, range.Length).SequenceEqual(source.Text.AsSpan(range.Start, range.Length));
    }

    // Finds a problem that a cluster has in every font.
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

            if (Rune.IsControl(new(scalar)))
            {
                return NoGlyph($"The control character U+{scalar:X4} has no glyph.", range, _faces[^1]);
            }
        }

        return null;
    }

    // Shapes a part of a run and adds its glyphs. Once the text is rejected, only the other problems in it matter.
    private void Shape(LineFace face, ScriptRun run, int first, int last)
    {
        if (IsRejected)
        {
            return;
        }

        // The features must be in the first font, also for text that it lacks.
        _ = _faces[0].PlanFor(style, run);
        var plan = face.PlanFor(style, run);
        var part = face.Mapped.Slice(first, last);
        _buffer.Clear();
        part.AddTo(_buffer);
        var glyphs = RunShaper.Shape(face.Face.ShapingFont, plan, _buffer);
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
                Replace(sources[i], NoGlyph("The font has no glyph for these characters together.", sources[i], face));
            }
            else if (isInvisible && cluster.Any(glyph => glyph.Advance != 0 || face.InkOf(glyph.GlyphId) is not null))
            {
                // The shaper hides the glyph of the character, unless a rule of the font replaced it with another one.
                Replace(sources[i], NoGlyph("The font shows characters that are invisible in a line.", sources[i], face));
            }
            else
            {
                foreach (var glyph in cluster)
                {
                    Add(face, glyph, sources[i]);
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
                && face.FindBlank(characters[0].Scalar) is { } blank)
            {
                // Nothing visible is lost. Keep a glyph for the range.
                Add(face, new ShapedGlyph(blank, cluster.Start, 0, 0, 0), cluster);
            }
            else
            {
                Replace(cluster, NoGlyph("The font removes every glyph for these characters.", cluster, face));
            }
        }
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

    // Adds a glyph after the others. A glyph of another font starts a new run.
    private void Add(LineFace face, ShapedGlyph glyph, SourceRange source)
    {
        if (_face != face)
        {
            Finish();
            _face = face;
        }

        _glyphs.Add(glyph);
        _ranges.Add(new(source.Start, source.Length));
    }

    // Places the glyphs of a run after the ones before it.
    private void Finish()
    {
        if (_face is not { } face || _glyphs.Count == 0)
        {
            return;
        }

        if (!IsRejected)
        {
            var offset = PenBeside(face);
            var start = face.Pen;
            foreach (var glyph in _glyphs)
            {
                if (face.InkOf(glyph.GlyphId) is { } ink)
                {
                    _ink = ink.Place(face.Scale, face.Pen + glyph.OffsetX, glyph.OffsetY, offset).Union(_ink);
                }

                face.Pen += glyph.Advance;
            }

            var placed = RunShaper.Scale(face.Scale, [.. _glyphs], start, offset);
            foreach (var glyph in placed)
            {
                // The pen after the glyph is the next origin, or the advance of the line.
                _ = CheckRange(glyph.OriginX + glyph.OffsetX);
                _ = CheckRange(glyph.OriginX);
                _ = CheckRange(glyph.OffsetX);
                _ = CheckRange(glyph.OffsetY);
                _ = CheckRange(glyph.Advance);
            }

            IncludeHeights(face);
            _runs.Add(new(face.Face, style.Size, placed, [.. _ranges]));
        }

        _glyphs.Clear();
        _ranges.Clear();
    }

    // Gets the advance of the glyphs so far that have another font, on the page.
    private double PenBeside(LineFace? face)
    {
        double pen = 0;
        foreach (var other in _faces)
        {
            pen += other == face ? 0 : other.Scale * other.Pen;
        }

        return pen;
    }

    // Some fonts store a distance below the baseline as a positive number. HarfBuzz ignores both signs too.
    private void IncludeHeights(LineFace face)
    {
        _ascent = Math.Max(_ascent, CheckRange(face.Scale * Math.Abs(face.Face.Ascender)));
        _descent = Math.Max(_descent, CheckRange(face.Scale * Math.Abs(face.Face.Descender)));
    }

    private bool IsRejected => !_replaces && _problems.Count > 0;

    private void ThrowIfRejected()
    {
        if (IsRejected)
        {
            throw new TypographyException(_problems.ToImmutable());
        }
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
        return new(TextDiagnosticCode.UnsupportedScript, message, range) { Script = script, Faces = style.Faces };
    }

    // Lists the fonts up to the last one that layout tried.
    private TextDiagnostic NoGlyph(string message, SourceRange range, LineFace last)
    {
        return new(TextDiagnosticCode.MissingGlyph, message, range) { Faces = style.Faces[..(last.Index + 1)] };
    }
}
