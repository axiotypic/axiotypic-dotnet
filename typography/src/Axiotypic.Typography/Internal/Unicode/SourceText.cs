// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Unicode;

namespace Axiotypic.Typography.Internal.Unicode;

/// <summary>
/// A text that is valid UTF-16, with the start of each grapheme: what a reader sees as one character.
/// It is immutable, so that threads can share it.
/// </summary>
internal sealed class SourceText
{
    private const uint ZeroWidthNonJoiner = 0x200C;

    private SourceText(string text)
    {
        Text = text;
        GraphemeStarts = FindGraphemes(text);
    }

    /// <summary>
    /// Gets the original text.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// Gets the position of the first UTF-16 unit of each grapheme, in order.
    /// </summary>
    public ImmutableArray<int> GraphemeStarts { get; }

    /// <summary>
    /// Reads a text, or gives the first UTF-16 unit that is half of a missing pair.
    /// </summary>
    public static bool TryCreate(string text, [NotNullWhen(true)] out SourceText? source, out SourceRange invalid)
    {
        var index = Utf16.IndexOfInvalidSubsequence(text);
        if (index >= 0)
        {
            source = null;
            invalid = new(index, 1);
            return false;
        }

        source = new(text);
        invalid = default;
        return true;
    }

    /// <summary>
    /// Gets the starts of the graphemes that start in a range, such as the parts of a ligature.
    /// </summary>
    public ReadOnlySpan<int> GraphemesIn(SourceRange range)
    {
        var first = FirstGraphemeFrom(range.Start);
        return GraphemeStarts.AsSpan()[first..FirstGraphemeFrom(range.End)];
    }

    /// <summary>
    /// Splits the text where the script changes, and at the start of each style. A style that starts inside a cluster
    /// applies from the next one, so the style of a run is the one in force where the run starts.
    /// </summary>
    /// <param name="styleStarts">Positions in the text, in order.</param>
    public ImmutableArray<ScriptRun> SplitRuns(params ReadOnlySpan<int> styleStarts)
    {
        var scripts = UnicodeLookup.SplitScripts(Text);
        if (styleStarts.IsEmpty)
        {
            return [.. scripts];
        }

        var runs = ImmutableArray.CreateBuilder<ScriptRun>();
        var nextStyle = 0;
        foreach (var run in scripts)
        {
            var start = run.Source.Start;
            for (; nextStyle < styleStarts.Length; nextStyle++)
            {
                if (styleStarts[nextStyle] <= start)
                {
                    continue;
                }

                var split = FirstClusterBetween(styleStarts[nextStyle], run.Source.End);
                if (split == run.Source.End)
                {
                    break;
                }

                runs.Add(run with { Source = new(start, split - start) });
                start = split;
            }

            runs.Add(run with { Source = new(start, run.Source.End - start) });
        }

        return runs.ToImmutable();
    }

    /// <summary>
    /// Gets whether a character starts a cluster, which shaping keeps together: a letter and its marks. The first
    /// character of a run always starts one.
    /// </summary>
    /// <remarks>
    /// As in HarfBuzz, a mark belongs to the cluster before it, although Unicode starts a new grapheme at a few marks. A
    /// non-joiner starts a cluster of its own inside a grapheme.
    /// </remarks>
    public static bool StartsCluster(uint scalar, bool startsGrapheme)
    {
        return scalar == ZeroWidthNonJoiner || (startsGrapheme && !UnicodeLookup.IsMark(scalar));
    }

    private int FirstClusterBetween(int position, int end)
    {
        var grapheme = FirstGraphemeFrom(position);
        while (position < end)
        {
            var startsGrapheme = grapheme < GraphemeStarts.Length && GraphemeStarts[grapheme] == position;
            grapheme += startsGrapheme ? 1 : 0;

            // A position in the middle of a pair is not valid, and gives a replacement character that starts nothing.
            _ = Rune.DecodeFromUtf16(Text.AsSpan(position), out var rune, out var length);
            if (StartsCluster((uint)rune.Value, startsGrapheme))
            {
                return position;
            }

            position += length;
        }

        return end;
    }

    private int FirstGraphemeFrom(int position)
    {
        var index = GraphemeStarts.BinarySearch(position);
        return index >= 0 ? index : ~index;
    }

    private static ImmutableArray<int> FindGraphemes(string text)
    {
        var starts = ImmutableArray.CreateBuilder<int>(text.Length);
        for (var start = 0; start < text.Length; start += UnicodeLookup.GetGraphemeLength(text.AsSpan(start)))
        {
            starts.Add(start);
        }

        return starts.DrainToImmutable();
    }
}
