// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

// Joins stop at the first row in output order that would exceed the output limit. Counting pairs alone
// needs no such limit, since the matcher keeps only one head or link per input row.
internal readonly record struct JoinRowLimit(JoinKind Kind, int MaxRows)
{
    internal long RowCount(long pairs, int unmatched) => Kind == JoinKind.Inner ? pairs : checked(pairs + unmatched);

    internal void Check(long pairs, int unmatched, int row, string side)
    {
        if (RowCount(pairs, unmatched) > MaxRows)
        {
            throw new InvalidOperationException($"Join would exceed {MaxRows} rows at {side} row {row}.");
        }
    }
}

// Each row in the input we visit points to the first matching lookup row, or -1.
// Next links later matches in input order. A unique lookup key needs no links.
internal readonly record struct JoinMatches(int[] Heads, int[]? Next, long PairCount, int UnmatchedCount)
{
    internal bool[] MatchedLookupRows(int count)
    {
        var matched = new bool[count];
        foreach (int head in Heads)
        {
            // Repeated keys share a chain. Visit its rows only on the first match.
            if (head >= 0 && !matched[head])
            {
                for (int row = head; row >= 0; row = Next is null ? -1 : Next[row])
                {
                    matched[row] = true;
                }
            }
        }

        return matched;
    }

    internal static JoinMatches Find<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right,
        JoinRelationship relationship, JoinRowLimit? limit,
        IReadOnlyCategorySet<T>? a = null, IReadOnlyCategorySet<T>? b = null, string? leftName = null, string? rightName = null)
        where T : IEquatable<T>
    {
        // Bind uniqueness and diagnostics to the caller's inputs before choosing the lookup side.
        var leftInput = new Input<T>(left, a, leftName, nameof(left),
            relationship is JoinRelationship.OneToOne or JoinRelationship.OneToMany);
        var rightInput = new Input<T>(right, b, rightName, nameof(right),
            relationship is JoinRelationship.OneToOne or JoinRelationship.ManyToOne);
        return limit?.Kind == JoinKind.Right
            ? FindInOrder(rightInput, leftInput, limit)
            : FindInOrder(leftInput, rightInput, limit);
    }

    private readonly ref struct Input<T>(ReadOnlySpan<T> values, IReadOnlyCategorySet<T>? categories,
        string? name, string side, bool unique) where T : IEquatable<T>
    {
        internal ReadOnlySpan<T> Values { get; } = values;
        internal IReadOnlyCategorySet<T>? Categories { get; } = categories;
        internal string? Name { get; } = name;
        internal string Side { get; } = side;
        internal bool Unique { get; } = unique;
    }

    private static JoinMatches FindInOrder<T>(Input<T> rows, Input<T> lookup, JoinRowLimit? limit)
        where T : IEquatable<T>
    {
        var rules = FrameKeys.Rules(rows.Categories, rows.Side);
        var first = FrameKeys.Positions(rules);
        var next = lookup.Unique ? null : new int[lookup.Values.Length];
        var counts = lookup.Unique ? null : new int[lookup.Values.Length];
        // Prepend to each chain in reverse order. A lookup gives the first row and the whole match count.
        for (int i = lookup.Values.Length - 1; i >= 0; i--)
        {
            var key = lookup.Values[i];
            if (CategorySet.IsMissing(key))
            {
                continue;
            }

            DataFrameExtensions.CheckCategory(lookup.Categories, key, i, lookup.Side);
            if (next is null || counts is null)
            {
                if (!first.TryAdd(key, i))
                {
                    throw Duplicate(lookup.Name, i, first[key], lookup.Side);
                }

                continue;
            }

            if (first.TryGetValue(key, out var previous))
            {
                next[i] = previous;
                counts[i] = checked(counts[previous] + 1);
            }
            else
            {
                next[i] = -1;
                counts[i] = 1;
            }

            first[key] = i;
        }

        var seen = rows.Unique ? FrameKeys.Positions(rules) : null;
        var heads = new int[rows.Values.Length];
        long pairs = 0;
        int unmatched = 0;
        for (int i = 0; i < rows.Values.Length; i++)
        {
            var key = rows.Values[i];
            int head = -1;
            if (!CategorySet.IsMissing(key))
            {
                DataFrameExtensions.CheckCategory(rows.Categories, key, i, rows.Side);
                if (seen is not null && !seen.TryAdd(key, i))
                {
                    throw Duplicate(rows.Name, seen[key], i, rows.Side);
                }

                if (first.TryGetValue(key, out var match))
                {
                    head = match;
                }
            }

            heads[i] = head;
            if (head < 0)
            {
                unmatched++;
            }
            else
            {
                pairs = checked(pairs + (counts is null ? 1 : counts[head]));
            }

            limit?.Check(pairs, unmatched, i, rows.Side);
        }

        return new(heads, next, pairs, unmatched);
    }

    private static ArgumentException Duplicate(string? name, int first, int second, string parameterName)
    {
        var column = name is null ? "" : $" in '{MessageText.Describe(name)}'";
        return new ArgumentException($"Duplicate key{column} at rows {first} and {second}.", parameterName);
    }
}
