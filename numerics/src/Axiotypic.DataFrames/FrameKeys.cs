// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

// Match values in their native type. An integer code per row lets a multi-column key avoid boxing cells.
internal static class FrameKeys
{
    internal static CategoryComparers<T> Rules<T>(IReadOnlyCategorySet<T>? categories, string parameterName)
        where T : IEquatable<T>
    {
        if (categories is null)
        {
            return new(SeededEqualityComparer<T>.Instance ?? EqualityComparer<T>.Default);
        }

        var rules = CategorySet.GetComparers(categories);
        if (rules.Sort is null && rules.Equality is null)
        {
            throw new ArgumentException("Supply a comparer for the custom category set.", parameterName);
        }

        return rules;
    }

    internal static IDictionary<T, int> Positions<T>(CategoryComparers<T> rules) where T : IEquatable<T> =>
        rules.Sort is null
            ? new Dictionary<T, int>(rules.Equality == EqualityComparer<T>.Default ? SeededEqualityComparer<T>.Instance : rules.Equality)
            : new SortedDictionary<T, int>(rules.Sort);

    internal static ColumnProfile Profile<T>(IReadOnlySeries<T> series, int index) where T : IEquatable<T>
    {
        var counts = Scan(series, FrameSeries<T>.Values(series, "frame"), codes: null, sort: false, "frame");
        return new(new(index, series), counts.Missing, counts.Distinct);
    }

    internal static int[] Ranks<T>(IReadOnlySeries<T> series, int[]? buffer = null) where T : IEquatable<T>
    {
        var values = FrameSeries<T>.Values(series, "frame");
        var codes = buffer ?? new int[values.Length];
        Scan(series, values, codes, sort: true, "frame");
        return codes;
    }

    internal static (int[] Codes, int Count, int MissingCode) GroupCodes<T>(IReadOnlySeries<T> series, int[]? buffer = null)
        where T : IEquatable<T>
    {
        var values = FrameSeries<T>.Values(series, "frame");
        var codes = buffer ?? new int[values.Length];
        var counts = Scan(series, values, codes, sort: false, "frame");
        return (codes, counts.Distinct + (counts.Missing > 0 ? 1 : 0), counts.MissingCode);
    }

    // For grouping, assign consecutive codes in input order, including a code for missing.
    // For sorting, use ranks instead and reserve -1 for missing, independently of sort direction.
    // A profile needs only the observed counts, so it skips the per-row output.
    private static (int Missing, int Distinct, int MissingCode) Scan<T>(
        IReadOnlySeries<T> series, ReadOnlySpan<T> values, int[]? codes, bool sort, string parameterName)
        where T : IEquatable<T>
    {
        var categories = FrameSeries<T>.Categories(series, parameterName);
        var rules = Rules(categories, parameterName);
        bool ordered = sort && categories is { IsOrdered: true, IsEmpty: false };
        // Like ModeCounter, use the faster default hash for small tables only. Preserve custom comparers.
        const int MaxDefaultHashes = 1_000;
        bool startSmall = !ordered && (rules.Equality == EqualityComparer<T>.Default || rules.Equality is SeededEqualityComparer<T>)
            && SeededEqualityComparer<T>.Instance is not null;
        var positions = startSmall ? new Dictionary<T, int>() : Positions(rules);
        if (ordered)
        {
            foreach (var key in categories!)
            {
                positions.Add(key, positions.Count);
            }
        }

        int missingCount = 0;
        int next = 0;
        int missing = -1;
        for (int row = 0; row < values.Length; row++)
        {
            var key = values[row];
            int code;
            if (CategorySet.IsMissing(key))
            {
                missingCount++;
                if (!sort && missing < 0)
                {
                    missing = next++;
                }

                code = missing;
            }
            else if (!positions.TryGetValue(key, out code))
            {
                if (ordered || (categories is { IsEmpty: false } && !categories.Contains(key)))
                {
                    throw new ArgumentException(
                        $"Column '{MessageText.Describe(series.Name ?? "")}' has an undeclared category at row {row}.",
                        parameterName);
                }

                code = next++;
                positions.Add(key, code);
                if (startSmall && positions.Count > MaxDefaultHashes)
                {
                    positions = new Dictionary<T, int>(positions, SeededEqualityComparer<T>.Instance);
                    startSmall = false;
                }
            }

            if (codes is not null)
            {
                codes[row] = code;
            }
        }

        if (codes is not null && sort && !ordered && next > 1)
        {
            Rank(codes, positions, Order(rules));
        }

        return (missingCount, positions.Count, missing);
    }

    // Sort one representative of each distinct key. Aliases remain tied.
    private static void Rank<T>(int[] codes, IDictionary<T, int> positions, IComparer<T> comparer)
    {
        var keys = positions.ToArray();
        Array.Sort(keys, (a, b) => comparer.Compare(a.Key, b.Key));
        var ranks = new int[keys.Length];
        // A custom equality rule can distinguish keys that tie in sort order, such as 1m and 1.0m.
        // Leave those ties to the next sort column or the original row position.
        int rank = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            if (i > 0 && comparer.Compare(keys[i - 1].Key, keys[i].Key) != 0)
            {
                rank++;
            }

            ranks[keys[i].Value] = rank;
        }

        for (int i = 0; i < codes.Length; i++)
        {
            if (codes[i] >= 0)
            {
                codes[i] = ranks[codes[i]];
            }
        }
    }

    internal static IComparer<T> Order<T>(CategoryComparers<T> rules) where T : IEquatable<T> =>
        rules.Sort ?? rules.Equality as IComparer<T> ?? DefaultOrder<T>();

    private static IComparer<T> DefaultOrder<T>()
    {
        if (typeof(T) == typeof(string))
        {
            return (IComparer<T>)(object)StringComparer.Ordinal;
        }

        if (typeof(T) == typeof(NaValue<string>))
        {
            return (IComparer<T>)(object)Comparer<NaValue<string>>.Create(
                static (a, b) => string.CompareOrdinal(a.Value, b.Value));
        }

        return Comparer<T>.Default;
    }
}
