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
        if (primary.FallbackFaces.IsEmpty || !s_scripts.Contains(run.Script))
        {
            Use(primary.Face);
            Add(source, run);
            return;
        }

        var mapped = MappedRun.Create(source, run, primary.Face.ShapingFont);
        var start = run.Source.Start;
        FontFace? previous = null;
        for (var i = 0; i < mapped.Characters.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = i;
            var range = ClusterAt(mapped, first, out i);
            var face = Choose(source, run with { Source = range }, mapped.Characters.AsSpan()[first..i]);
            if (previous is not null && previous != face)
            {
                Use(previous);
                Add(source, run with { Source = new(start, range.Start - start) });
                start = range.Start;
            }

            previous = face;
        }

        Use(previous ?? primary.Face);
        Add(source, run with { Source = new(start, run.Source.End - start) });
    }

    private void Use(FontFace face)
    {
        if (Current.Face != face)
        {
            _offset = CheckRange(_offset + Scale(_pen));
            _pen = 0;
            _alternate = face == primary.Face ? null : primary.ForFace(face);
            _scale = Current.Size / face.UnitsPerEm;
            CheckStyle();
        }
    }

    private FontFace Choose(SourceText source, ScriptRun cluster, ReadOnlySpan<MappedCharacter> characters)
    {
        FontFace? usable = null;
        if (Covers(primary.Face, characters))
        {
            if (!HasSelector(characters))
            {
                return primary.Face;
            }

            usable = primary.Face;
        }

        for (var i = 0; i < primary.FallbackFaces.Length; i++)
        {
            if (i == MaxFallbacks)
            {
                throw new TypographyException(new TextDiagnostic(TextDiagnosticCode.LimitExceeded,
                    $"A cluster needs more than {MaxFallbacks} fallback attempts.", cluster));
            }

            var face = primary.FallbackFaces[i];
            var mapped = MappedRun.Create(source, cluster, face.ShapingFont);
            if (Covers(face, mapped.Characters.AsSpan()))
            {
                if (!HasSelector(mapped.Characters.AsSpan()))
                {
                    return face;
                }

                usable ??= face;
            }
        }

        return usable ?? primary.Face;
    }

    private static bool Covers(FontFace face, ReadOnlySpan<MappedCharacter> characters)
    {
        foreach (var item in characters)
        {
            if (item.Variant == 0 && !UnicodeLookup.IsHiddenOnLine(item.Scalar) && face.GetGlyphId((int)item.Scalar) == 0)
            {
                return false;
            }
        }

        return true;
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
