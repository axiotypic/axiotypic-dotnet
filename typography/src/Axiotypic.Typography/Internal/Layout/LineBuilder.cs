// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Unicode;
using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Layout;

/// <summary>Sets one text on one line. Use an instance once.</summary>
/// <remarks>
/// It splits the text by script and face. The pen stays in whole font units until the face changes.
/// </remarks>
internal sealed partial class LineBuilder(string text, TextStyle primary, CancellationToken cancellationToken)
{
    private const char Replacement = '\uFFFD';
    private const int MissingGlyph = 0;

    // Zyyy is for a run of only shared characters, such as digits.
    private static readonly string[] s_scripts = ["Zyyy", "Latn", "Grek", "Cyrl"];

    private readonly bool _replaces = primary.UnsupportedText == UnsupportedText.Replace;

    // The severity of a problem that a replacement glyph can stand for.
    private readonly TextDiagnosticSeverity _replaceable =
        primary.UnsupportedText == UnsupportedText.Replace ? TextDiagnosticSeverity.Warning : TextDiagnosticSeverity.Error;

    private TextStyle? _alternate;
    private TextStyle Current => _alternate ?? primary;
    private double _scale = primary.Size / primary.Face.UnitsPerEm;
    private double _offset;
    private double _ascent;
    private double _descent;
    private bool _isRejected;
    private readonly ImmutableArray<TextDiagnostic>.Builder _problems = ImmutableArray.CreateBuilder<TextDiagnostic>();
    private readonly ImmutableArray<GlyphRun>.Builder _runs = ImmutableArray.CreateBuilder<GlyphRun>();

    // The glyphs of the current run.
    private readonly List<ShapedGlyph> _glyphs = [];
    private readonly List<TextRange> _ranges = [];

    private readonly ShapeBuffer _buffer = new();
    private long _pen;
    private Ink? _ink;

    /// <summary>Makes the line, or says why the text or the style does not allow one.</summary>
    /// <param name="line">The line, or <see langword="null"/> if the method returns <see langword="false"/>.</param>
    /// <param name="diagnostics">The reasons that there is no line, or the diagnostics of the line.</param>
    /// <returns><see langword="true"/> if there is a line.</returns>
    /// <exception cref="TypographyException">
    /// The font is damaged, lacks a feature that the style turns on or needs an unsupported rule, or the line goes past a limit.
    /// </exception>
    public bool TryBuild([NotNullWhen(true)] out TextLine? line, out ImmutableArray<TextDiagnostic> diagnostics)
    {
        line = null;
        cancellationToken.ThrowIfCancellationRequested();
        if (ShapePlanner.FindProblem(primary) is { } problem)
        {
            diagnostics = [new(problem.Code, problem.Message, new SourceRange(0, text.Length))];
            return false;
        }

        CheckMetrics();

        // A line break stops layout even with replacement.
        AddLineBreaks();
        if (_isRejected)
        {
            diagnostics = _problems.DrainToImmutable();
            return false;
        }

        _buffer.ShareLimits(text.Length);
        if (Read() is not { } source)
        {
            diagnostics = _problems.DrainToImmutable();
            return false;
        }

        foreach (var run in source.SplitRuns())
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddRuns(source, run);
        }

        diagnostics = _problems.DrainToImmutable();
        if (_isRejected)
        {
            return false;
        }

        line = new(
            text,
            CheckRange(_offset + Scale(_pen)),
            _ascent,
            _descent,
            _ink is { } ink ? new(ink.Left, -ink.Top, ink.Right, -ink.Bottom) : null,
            _runs.DrainToImmutable(),
            diagnostics);
        return true;
    }

    // Include the primary face even on an empty line, then each fallback used.
    private void CheckMetrics()
    {
        // Below this size, one font unit has fewer correct digits than a double normally holds, or is zero.
        if (!double.IsNormal(_scale))
        {
            throw new TypographyException(new TextDiagnostic(
                TextDiagnosticCode.LimitExceeded, $"The size {Current.Size:R} is too small to place glyphs.", new SourceRange(0, text.Length)));
        }

        _ascent = Math.Max(_ascent, Scale(Math.Abs(Current.Face.Ascender)));
        _descent = Math.Max(_descent, Scale(Math.Abs(Current.Face.Descender)));
    }

    private void AddLineBreaks()
    {
        // The characters that always end a line in UAX #14, https://www.unicode.org/reports/tr14/.
        const string Breaks = "\n\v\f\r\u0085\u2028\u2029";
        for (var i = 0; i < text.Length; i++)
        {
            if (Breaks.Contains(text[i], StringComparison.Ordinal))
            {
                var length = text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                Report(new(TextDiagnosticCode.LineBreak, "A single line cannot hold a line break.", new SourceRange(i, length)));
                i += length - 1;
            }
        }
    }

    // Reads the text. With replacement, each half of a missing pair becomes U+FFFD, so that every position stays the same.
    // Without it, lists each half and gives null.
    private SourceText? Read()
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
                Report(InvalidText(new(i, 1)));
            }

            var next = Utf16.IndexOfInvalidSubsequence(characters.AsSpan(i + 1));
            i = next < 0 ? characters.Length : i + 1 + next;
        }

        if (_isRejected)
        {
            return null;
        }

        return SourceText.TryCreate(new(characters), out source, out _)
            ? source
            : throw new InvalidOperationException("The repaired text is not valid.");
    }

    private void Add(SourceText source, MappedRun mapped)
    {
        // Shape the clusters between two problems together, because the glyph of a character can depend on the others.
        var characters = mapped.Characters;

        // Check the features first, because the text can have no part to shape. They do not matter for a run of only
        // characters whose script or direction the library lacks, such as an Arabic question mark.
        if (_replaces && !characters.All(character => UnicodeLookup.IsRightToLeft(character.Scalar)
            || UnicodeLookup.IsForOtherScripts(character.Scalar, s_scripts, out _)))
        {
            _ = Current.PlanFor(mapped.Run);
        }

        var shapedTo = 0;
        for (var first = 0; first < characters.Length;)
        {
            var cluster = ClusterAt(mapped, first, out var last);
            cancellationToken.ThrowIfCancellationRequested();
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
        var mapped = MappedRun.Create(source, run, Current.Face.ShapingFont);
        var start = run.Source.Start;
        for (var first = 0; first < mapped.Characters.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cluster = ClusterAt(mapped, first, out first);
            if (IsRepaired(source, cluster))
            {
                AddProblem(start, cluster.Start);
                Report(InvalidText(cluster));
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
                Report(UnsupportedScript(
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
        Report(problem);
        if (_replaces)
        {
            AddBox(cluster);
        }
    }

    private void AddBox(SourceRange cluster)
    {
        Add(new ShapedGlyph(MissingGlyph, cluster.Start, Current.Face.GetAdvance(MissingGlyph), 0, 0), cluster);
    }

    private bool IsRepaired(SourceText source, SourceRange range)
    {
        return !text.AsSpan(range.Start, range.Length).SequenceEqual(source.Text.AsSpan(range.Start, range.Length));
    }

    private TextDiagnostic? FindProblem(SourceText source, ReadOnlySpan<MappedCharacter> cluster, SourceRange range)
    {
        if (TextProblem(source, cluster, range) is { } problem)
        {
            return problem;
        }

        if (Unavailable(Current.Face, cluster) is not { } missing)
        {
            return null;
        }

        var message = missing.Visible
            ? $"The font has a visible glyph for U+{missing.Scalar:X4}, which is invisible in a line."
            : $"The font has no glyph for U+{missing.Scalar:X4}.";
        return NoGlyph(message, range, all: true);
    }

    // These problems cannot be remedied by a different face.
    private TextDiagnostic? TextProblem(SourceText source, ReadOnlySpan<MappedCharacter> cluster, SourceRange range)
    {
        if (IsRepaired(source, range))
        {
            return InvalidText(range);
        }

        foreach (var mapped in cluster)
        {
            var scalar = mapped.Scalar;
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
                return new(TextDiagnosticCode.MissingGlyph, $"The control character U+{scalar:X4} has no glyph.", range)
                {
                    Severity = _replaceable,
                    Faces = [primary.Face],
                };
            }
        }

        return null;
    }

    // Shapes a part of a run and adds its glyphs. Once the text is rejected, only the other problems in it matter.
    private void Shape(MappedRun run, int first, int last)
    {
        if (first == last)
        {
            return;
        }

        if (_isRejected)
        {
            ReportSelectors(run, first, last);
            return;
        }

        var part = run.Slice(first, last);
        var font = Current.Face.ShapingFont;
        var plan = Current.PlanFor(run.Run);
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
            var start = character;
            while (character < part.Characters.Length && part.Characters[character].Cluster < sources[i].End)
            {
                character++;
            }

            var isInvisible = IsInvisible(part.Characters.AsSpan()[start..character]);
            var onlyHidden = true;
            var missing = false;
            var visible = false;
            for (var j = i; j < next; j++)
            {
                if (_buffer.Inputs[j].Control == 0)
                {
                    onlyHidden = false;
                    missing |= glyphs[j].GlyphId == MissingGlyph;
                    visible |= isInvisible && (glyphs[j].Advance != 0 || Current.Face.GetInk(glyphs[j].GlyphId) is not null);
                }
            }

            if (onlyHidden && !isInvisible)
            {
                // A surviving control cannot stand for a letter the font deleted.
                AddRemoved(part, start, character);
            }
            else if (missing)
            {
                Replace(sources[i], NoGlyph("The font has no glyph for these characters together.", sources[i]));
            }
            else if (visible)
            {
                // FindProblem checked the glyph of the character, but a rule can change it or its advance.
                Replace(sources[i], NoGlyph("The font shows characters that are invisible in a line.", sources[i]));
            }
            else
            {
                ReportSelectors(part, start, character);
                for (var j = i; j < next; j++)
                {
                    Add(glyphs[j] with { IsHidden = _buffer.Inputs[j].Control != 0 }, sources[i]);
                }
            }

            i = next;
        }

        if (glyphs.IsEmpty)
        {
            AddRemoved(part, 0, part.Characters.Length);
        }
    }

    // Wait for shaping so a later selector warning cannot precede an earlier error or describe a replaced base.
    // Even when a ligature spans several clusters, report each request against its original cluster.
    private void ReportSelectors(MappedRun run, int first, int last)
    {
        for (var i = first; i < last;)
        {
            if (!UnicodeLookup.IsSelector(run.Characters[i].Scalar))
            {
                i++;
                continue;
            }

            var cluster = ClusterAt(run, i, out i);
            Report(new(TextDiagnosticCode.UnsupportedPresentation,
                "No supplied face supports the requested variation.", cluster)
            {
                Severity = TextDiagnosticSeverity.Warning,
                Faces = FacesTried(all: true),
            });
        }
    }

    // No glyph can represent the deleted text. Keep the original clusters for diagnostics and replacements.
    private void AddRemoved(MappedRun part, int first, int last)
    {
        while (first < last)
        {
            var start = first;
            var cluster = ClusterAt(part, start, out first);
            if (IsInvisible(part.Characters.AsSpan()[start..first]))
            {
                ReportSelectors(part, start, first);
                // Nothing visible is lost. Keep a slot for the range.
                Add(new ShapedGlyph(Current.Face.GetGlyphId((int)part.Characters[start].Scalar), cluster.Start, 0, 0, 0)
                {
                    IsHidden = true,
                }, cluster);
            }
            else
            {
                Replace(cluster, NoGlyph("The font removes every glyph for these characters.", cluster));
            }
        }
    }

    private static bool IsInvisible(ReadOnlySpan<MappedCharacter> characters)
    {
        foreach (var character in characters)
        {
            if (!UnicodeLookup.IsDefaultIgnorable(character.Scalar))
            {
                return false;
            }
        }

        return true;
    }

    private void Add(ShapedGlyph glyph, SourceRange source)
    {
        _glyphs.Add(glyph);
        _ranges.Add(new(source.Start, source.Length));
    }

    // Places the glyphs of a run after the ones before it.
    private void Finish()
    {
        if (!_isRejected)
        {
            var start = _pen;
            foreach (var glyph in _glyphs)
            {
                if (!glyph.IsHidden && Current.Face.GetInk(glyph.GlyphId) is { } ink)
                {
                    var at = ink.Move(_pen + glyph.OffsetX, glyph.OffsetY);
                    _ink = new Ink(CheckRange(_offset + Scale(at.Left)), Scale(at.Bottom),
                        CheckRange(_offset + Scale(at.Right)), Scale(at.Top)).Union(_ink);
                }

                _pen += glyph.Advance;
            }

            var placed = RunShaper.Scale(Current, CollectionsMarshal.AsSpan(_glyphs), start, _offset);
            foreach (var glyph in placed)
            {
                // The pen after the glyph is the next origin, or the advance of the line.
                _ = CheckRange(glyph.OriginX + glyph.OffsetX);
                _ = CheckRange(glyph.OriginX);
                _ = CheckRange(glyph.OffsetX);
                _ = CheckRange(glyph.OffsetY);
                _ = CheckRange(glyph.Advance);
            }

            _runs.Add(new(Current.Face, Current.Size, placed, [.. _ranges]));
        }

        _glyphs.Clear();
        _ranges.Clear();
    }

    private void Report(TextDiagnostic problem)
    {
        _problems.Add(problem);
        _isRejected |= problem.Severity == TextDiagnosticSeverity.Error;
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
                TextDiagnosticCode.LimitExceeded, $"The line is too large at the size {Current.Size:R}.", new SourceRange(0, text.Length)));
    }

    private TextDiagnostic InvalidText(SourceRange range)
    {
        return new(TextDiagnosticCode.InvalidText, "The text has half of a surrogate pair.", range) { Severity = _replaceable };
    }

    private TextDiagnostic UnsupportedScript(string message, SourceRange range, string? script)
    {
        return new(TextDiagnosticCode.UnsupportedScript, message, range)
        {
            Severity = _replaceable,
            Script = script,
            Faces = [primary.Face],
        };
    }

    private TextDiagnostic NoGlyph(string message, SourceRange range, bool all = false)
    {
        return new(TextDiagnosticCode.MissingGlyph, message, range) { Severity = _replaceable, Faces = FacesTried(all) };
    }

    // A failed character search tries every fallback. A later shaping error stops at the selected face.
    private ImmutableArray<FontFace> FacesTried(bool all)
    {
        var count = all ? primary.FallbackFaces.Length
            : Current.Face == primary.Face ? 0 : primary.FallbackFaces.IndexOf(Current.Face) + 1;
        return [primary.Face, .. primary.FallbackFaces.AsSpan()[..count]];
    }
}
