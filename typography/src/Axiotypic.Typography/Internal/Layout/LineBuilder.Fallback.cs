// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Layout;

internal sealed partial class LineBuilder
{
    internal const int MaxFallbacks = 8;

    // Pick a face for a whole cluster. Join adjacent choices before shaping so that kerning and
    // contextual lookups see the same neighbors they would have seen with just one face.
    private void AddRuns(SourceText source, ScriptRun run)
    {
        if (!s_scripts.Contains(run.Script))
        {
            Use(primary.Face);
            AddUnsupported(source, run);
            return;
        }

        var mapped = MappedRun.Create(source, run, primary.Face.ShapingFont);
        if (primary.FallbackFaces.IsEmpty)
        {
            Add(source, mapped);
            return;
        }

        var start = 0;
        (FontFace Face, MappedRun? FirstCluster) previous = (primary.Face, null);
        for (var i = 0; i < mapped.Characters.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = i;
            var range = ClusterAt(mapped, first, out i);
            var choice = Choose(source, run with { Source = range }, mapped.Characters.AsSpan()[first..i]);
            if (previous.Face != choice.Face)
            {
                if (first > start)
                {
                    AddThrough(first, range.Start);
                }

                start = first;
                previous = choice;
            }
        }

        AddThrough(mapped.Characters.Length, run.Source.End);

        // Reuse the primary mapping or the single fallback cluster we already mapped to check coverage.
        void AddThrough(int last, int end)
        {
            Use(previous.Face);
            if (previous.FirstCluster is not { } first)
            {
                Add(source, mapped.Slice(start, last));
                return;
            }

            var from = first.Run.Source.Start;
            Add(source, first.Run.Source.End == end
                ? first
                : MappedRun.Create(source, run with { Source = new(from, end - from) }, previous.Face.ShapingFont));
        }
    }

    private void Use(FontFace face)
    {
        if (Current.Face != face)
        {
            _offset = CheckRange(_offset + Scale(_pen));
            _pen = 0;
            _alternate = primary.ForFace(face);
            _scale = Current.Size / face.UnitsPerEm;
            CheckMetrics();
        }
    }

    private (FontFace Face, MappedRun? FirstCluster) Choose(
        SourceText source, ScriptRun cluster, ReadOnlySpan<MappedCharacter> characters)
    {
        var covered = Unavailable(primary.Face, characters) is null;
        if ((covered && !HasSelector(characters)) || TextProblem(source, characters, cluster.Source) is not null)
        {
            return (primary.Face, null);
        }

        // Keep the first face that covers the base in case no face has the requested variation.
        (FontFace Face, MappedRun? FirstCluster) usable = (primary.Face, null);
        for (var i = 0; i < primary.FallbackFaces.Length; i++)
        {
            if (i == MaxFallbacks)
            {
                throw new TypographyException(new TextDiagnostic(TextDiagnosticCode.LimitExceeded,
                    $"A cluster needs more than {MaxFallbacks} fallback attempts.", cluster));
            }

            var face = primary.FallbackFaces[i];
            var mapped = MappedRun.Create(source, cluster, face.ShapingFont);
            if (Unavailable(face, mapped.Characters.AsSpan()) is null)
            {
                if (!HasSelector(mapped.Characters.AsSpan()))
                {
                    return (face, mapped);
                }

                if (!covered)
                {
                    usable = (face, mapped);
                    covered = true;
                }
            }
        }

        return usable;
    }

    // Coverage and the final diagnostic must agree on which characters the face can show.
    private static (uint Scalar, bool Visible)? Unavailable(FontFace face, ReadOnlySpan<MappedCharacter> characters)
    {
        foreach (var item in characters)
        {
            if (UnicodeLookup.IsHiddenOnLine(item.Scalar))
            {
                continue;
            }

            var glyph = item.Variant != 0 ? (int)item.Variant : face.GetGlyphId((int)item.Scalar);
            if (glyph == MissingGlyph)
            {
                return (item.Scalar, false);
            }

            if (UnicodeLookup.IsDefaultIgnorable(item.Scalar) && (face.GetAdvance(glyph) != 0 || face.GetInk(glyph) is not null))
            {
                return (item.Scalar, true);
            }
        }

        return null;
    }

    private static bool HasSelector(ReadOnlySpan<MappedCharacter> characters)
    {
        foreach (var item in characters)
        {
            if (UnicodeLookup.IsSelector(item.Scalar))
            {
                return true;
            }
        }

        return false;
    }
}
