// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

// Joins stop at the first left row that would exceed the output limit. Counting pairs alone
// needs no such limit, since the matcher keeps only one head or link per input row.
internal readonly record struct JoinRowLimit(JoinKind Kind, int MaxRows)
{
    internal long RowCount(long pairs, int unmatchedLeft) => Kind == JoinKind.Inner ? pairs : checked(pairs + unmatchedLeft);

    internal void Check(long pairs, int unmatchedLeft, int row)
    {
        if (RowCount(pairs, unmatchedLeft) > MaxRows)
        {
            throw new InvalidOperationException($"Join would exceed {MaxRows} rows at left row {row}.");
        }
    }
}

// Each left row points to its first matching right row, or -1. Next links later right rows
// with the same key in source order. A unique right key needs no links.
internal readonly record struct JoinMatches(int[] Heads, int[]? Next, long PairCount, int UnmatchedLeftCount)
{
    internal bool[] MatchedRight(int rightCount)
    {
        var matched = new bool[rightCount];
        foreach (int head in Heads)
        {
            // Repeated left keys share a chain. Visit its right rows only on the first match.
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
        var rules = FrameKeys.Rules(a, nameof(left));
        var first = FrameKeys.Positions(rules);
        bool uniqueRight = relationship is JoinRelationship.OneToOne or JoinRelationship.ManyToOne;
        var next = uniqueRight ? null : new int[right.Length];
        var counts = uniqueRight ? null : new int[right.Length];
        // Prepend to each chain in reverse order. A lookup gives the first row and the whole match count.
        for (int i = right.Length - 1; i >= 0; i--)
        {
            var key = right[i];
            if (CategorySet.IsMissing(key))
            {
                continue;
            }

            DataFrameExtensions.CheckCategory(b, key, i, nameof(right));
            if (next is null || counts is null)
            {
                if (!first.TryAdd(key, i))
                {
                    throw Duplicate(rightName, i, first[key], nameof(right));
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

        var seen = relationship is JoinRelationship.OneToOne or JoinRelationship.OneToMany ? FrameKeys.Positions(rules) : null;
        var heads = new int[left.Length];
        long pairs = 0;
        int unmatchedLeft = 0;
        for (int i = 0; i < left.Length; i++)
        {
            var key = left[i];
            int head = -1;
            if (!CategorySet.IsMissing(key))
            {
                DataFrameExtensions.CheckCategory(a, key, i, nameof(left));
                if (seen is not null && !seen.TryAdd(key, i))
                {
                    throw Duplicate(leftName, seen[key], i, nameof(left));
                }

                if (first.TryGetValue(key, out var match))
                {
                    head = match;
                }
            }

            heads[i] = head;
            if (head < 0)
            {
                unmatchedLeft++;
            }
            else
            {
                pairs = checked(pairs + (counts is null ? 1 : counts[head]));
            }

            limit?.Check(pairs, unmatchedLeft, i);
        }

        return new(heads, next, pairs, unmatchedLeft);
    }

    private static ArgumentException Duplicate(string? name, int first, int second, string parameterName)
    {
        var column = name is null ? "" : $" in '{MessageText.Describe(name)}'";
        return new ArgumentException($"Duplicate key{column} at rows {first} and {second}.", parameterName);
    }
}
