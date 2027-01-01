// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// Merges Cosmos session tokens without losing progress in any partition key range.
/// </summary>
/// <remarks>
/// A session token has an entry for each partition key range, such as <c>0:-1#120,1:-1#75</c>. An entry holds
/// log sequence numbers (LSNs), which count the writes that a range has stored. The rules here are the ones
/// that the Cosmos SDK applies by default when it merges two entries.
/// </remarks>
public static class CosmosSessionTokens
{
    /// <summary>
    /// Merges two session tokens for the same container.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The result has every range that either token has. For a range that both have, it keeps the greatest LSN,
    /// overall and for each region. If the two entries have different versions, because the regions of the
    /// account changed, it takes the regions and the overall LSN of the newer version, and keeps the greatest
    /// LSN of each region that is in both.
    /// </para>
    /// <para>
    /// It fails if either token is malformed or in a format that it does not know, or if two entries for a
    /// range cannot be compared: they have different formats, or the same version with different regions.
    /// </para>
    /// <para>
    /// A token can have several entries for one range, such as <c>0:1#10,00:1#12</c>. All entries for a range, from
    /// both tokens, follow these rules together. The newest version decides the regions, and each region keeps its
    /// greatest LSN from any entry. If any two of the entries cannot be compared, the method fails, even if a third
    /// has a newer version. The order of the entries and of the two tokens does not matter.
    /// </para>
    /// <para>
    /// A token does not say which container it came from, so this method cannot check that both came from the
    /// same one.
    /// </para>
    /// </remarks>
    /// <param name="first">A session token. A token that is null or empty has no progress.</param>
    /// <param name="second">Another session token. A token that is null or empty has no progress.</param>
    /// <param name="merged">The merged token, with its ranges in numerical order, or null if the method returns
    /// <see langword="false"/>. It is empty if both tokens are null or empty.</param>
    /// <returns><see langword="true"/> if the tokens were merged.</returns>
    public static bool TryMerge(string? first, string? second, [NotNullWhen(true)] out string? merged)
    {
        var entries = new List<(uint Range, RangeProgress Progress)>();

        if (!TryAdd(first, entries) || !TryAdd(second, entries) || !TryMergeRanges(entries))
        {
            merged = null;
            return false;
        }

        merged = string.Join(
            ',',
            entries.Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Range}:{entry.Progress}")));

        return true;
    }

    private static bool TryAdd(string? token, List<(uint Range, RangeProgress Progress)> entries)
    {
        if (string.IsNullOrEmpty(token))
        {
            return true;
        }

        foreach (var segment in token.AsSpan().Split(','))
        {
            var entry = token.AsSpan(segment);
            var separator = entry.IndexOf(':');

            if (separator < 0
                || !RangeProgress.TryParseId(entry[..separator], out var range)
                || !RangeProgress.TryParse(entry[(separator + 1)..], out var progress))
            {
                return false;
            }

            entries.Add((range, progress));
        }

        return true;
    }

    /// <summary>
    /// Leaves one entry for each range, in numerical order. Returns false if two entries cannot be compared.
    /// </summary>
    private static bool TryMergeRanges(List<(uint Range, RangeProgress Progress)> entries)
    {
        // Puts the entries of a range together, newest version first. Entries of the same version are then neighbors, so
        // a newer version cannot hide that two of them have different regions.
        entries.Sort(static (left, right) => left.Range != right.Range
            ? left.Range.CompareTo(right.Range)
            : right.Progress.CompareVersion(left.Progress));

        var count = 0;
        RangeProgress? previous = null;

        foreach (var (range, progress) in CollectionsMarshal.AsSpan(entries))
        {
            if (previous is null || entries[count - 1].Range != range)
            {
                entries[count++] = (range, progress);
            }
            else if (!progress.IsComparableTo(previous))
            {
                return false;
            }
            else
            {
                entries[count - 1].Progress.Add(progress);
            }

            previous = progress;
        }

        entries.RemoveRange(count, entries.Count - count);
        return true;
    }
}
