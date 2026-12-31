// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;
using Axiotypic.Typography.Internal.SharpAstro;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.Shaping;

/// <summary>
/// A run of text in the form that suits one face, with the way back to the original text. Each supported variation
/// sequence occupies one slot. Other characters keep their canonical meaning.
/// </summary>
/// <remarks>
/// This decides the clusters. The shaper sorts marks and joins them to their letters too, for text that it gets without
/// a map, but it finds nothing left to change here.
/// </remarks>
internal sealed class MappedRun
{
    private MappedRun(ScriptRun run, ImmutableArray<MappedCharacter> characters)
    {
        Run = run;
        Characters = characters;
    }

    /// <summary>
    /// Gets the part of the original text, and its script.
    /// </summary>
    public ScriptRun Run { get; }

    /// <summary>
    /// Gets the characters to shape. Their clusters are in the order of the text.
    /// </summary>
    public ImmutableArray<MappedCharacter> Characters { get; }

    /// <summary>
    /// Maps a run from <see cref="SourceText.SplitRuns"/> of the same text.
    /// </summary>
    /// <remarks>
    /// This chooses the form for text from left to right. From right to left, HarfBuzz mirrors characters such as '&lt;'
    /// before it chooses, which can give another form.
    /// </remarks>
    public static MappedRun Create(SourceText source, ScriptRun run, ShapingFont font)
    {
        var characters = ImmutableArray.CreateBuilder<MappedCharacter>(run.Source.Length);
        GraphemeNormalizer? normalizer = null;
        List<MappedCharacter> part = [];
        var cluster = run.Source.Start;
        var graphemes = source.GraphemesIn(run.Source);
        for (var position = run.Source.Start; position < run.Source.End;)
        {
            _ = Rune.DecodeFromUtf16(source.Text.AsSpan(position), out var rune, out var length);
            var scalar = (uint)rune.Value;
            var startsGrapheme = !graphemes.IsEmpty && graphemes[0] == position;
            graphemes = startsGrapheme ? graphemes[1..] : graphemes;

            if (SourceText.StartsCluster(scalar, startsGrapheme))
            {
                cluster = position;
            }

            // Format 14 names the original base. Normalization could replace it with a different scalar.
            if (UnicodeLookup.IsSelector(scalar) && part.Count > 0 && part[^1].Cluster == cluster
                && font.Variant(part[^1].Scalar, scalar) is > 0 and var glyph)
            {
                var previous = part[^1];
                part.RemoveAt(part.Count - 1);
                FlushPart();
                characters.Add(previous with { Variant = glyph, Source = previous.Source.Union(new(position, length)) });
            }
            else
            {
                // Marks do not compose across an invisible character, including an unsupported selector.
                if (startsGrapheme || UnicodeLookup.IsDefaultIgnorable(scalar))
                {
                    FlushPart();
                }

                part.Add(new(scalar, cluster, new(position, length)));
            }

            position += length;
        }

        FlushPart();
        return new(run, characters.DrainToImmutable());

        void FlushPart()
        {
            if (part.Count == 0)
            {
                return;
            }

            // A run of single characters with their own glyphs needs no normalization buffers.
            if (part.Count == 1 && GraphemeNormalizer.CanKeep(font, part[0].Scalar))
            {
                characters.Add(part[0]);
            }
            else
            {
                normalizer ??= new(font);
                characters.AddRange(normalizer.Normalize(part));
            }

            part.Clear();
        }
    }

    /// <summary>
    /// Gets a part of the run, from one character up to another. Each of them starts a cluster.
    /// </summary>
    public MappedRun Slice(int first, int last)
    {
        if (first == 0 && last == Characters.Length)
        {
            return this;
        }

        var start = first == 0 ? Run.Source.Start : Characters[first].Cluster;
        var end = last == Characters.Length ? Run.Source.End : Characters[last].Cluster;
        return new(Run with { Source = new(start, end - start) }, Characters[first..last]);
    }

    /// <summary>
    /// Adds the characters to a buffer, ready for <see cref="Shaper.Shape"/>.
    /// </summary>
    public void AddTo(ShapeBuffer buffer)
    {
        foreach (var character in Characters)
        {
            var control = UnicodeLookup.IsHiddenOnLine(character.Scalar) ? character.Scalar : 0;
            buffer.Add(character.Scalar, character.Cluster, new(control, character.Variant));
        }
    }

    /// <summary>
    /// Gets the original text of each glyph, after shaping a buffer that holds this run and no other.
    /// </summary>
    /// <remarks>
    /// Glyphs of one cluster share its range. Text that the font gave no glyph belongs to the cluster before it, or to
    /// the first one, so that the ranges cover the whole run. If the run has no glyph at all, there are no ranges.
    /// <see cref="SourceText.GraphemesIn"/> gives the parts of a ligature.
    /// </remarks>
    public ImmutableArray<SourceRange> GetGlyphSources(ShapeBuffer buffer)
    {
        var clusters = buffer.Clusters;
        var sources = new SourceRange[clusters.Length];
        var forward = buffer.Direction == ShapeDirection.LeftToRight;
        var end = Run.Source.End;

        // From the last glyph in the order of the text to the first, so that each range ends where the next one starts.
        for (var last = clusters.Length - 1; last >= 0;)
        {
            var first = last;
            while (first > 0 && clusters[InTextOrder(first - 1)] == clusters[InTextOrder(last)])
            {
                first--;
            }

            var start = first == 0 ? Run.Source.Start : clusters[InTextOrder(first)];
            for (; last >= first; last--)
            {
                sources[InTextOrder(last)] = new(start, end - start);
            }

            end = start;
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(sources);

        int InTextOrder(int index)
        {
            return forward ? index : sources.Length - 1 - index;
        }
    }
}
