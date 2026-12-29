// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class DataFrameExtensions
{
    /// <summary>Copies the rows of the first frame followed by those of the second, in the first frame's column order.</summary>
    /// <remarks>Columns match by ordinal name. Both frames must have the same names, types, labels, category
    /// sets and category order. Use SelectColumns on both frames to append a subset.</remarks>
    /// <exception cref="ArgumentException">The two schemas differ or a name is blank or repeated.</exception>
    /// <exception cref="OverflowException">The result would exceed the maximum array length.</exception>
    public static ReadOnlyDataFrame AppendRows(this IReadOnlyDataFrame frame, IReadOnlyDataFrame second)
    {
        ArgumentNullException.ThrowIfNull(second);
        var left = NamedColumns(frame, nameof(frame));
        var right = NamedColumns(second, nameof(second));
        if (left.Count != right.Count)
        {
            throw new ArgumentException("Both frames must have the same columns.", nameof(second));
        }

        if ((long)left.RowCount + right.RowCount > Array.MaxLength)
        {
            throw new OverflowException("The appended rows would exceed the maximum array length.");
        }

        var sources = new IReadOnlySeries[left.Count];
        for (int i = 0; i < left.Count; i++)
        {
            var (name, series) = left[i];
            if (!right.TryFind(name!, out var match))
            {
                throw new ArgumentException($"Missing column '{MessageText.Describe(name)}'.", nameof(second));
            }

            sources[i] = right[match.First].Series;
            Series.OperationsFor(series).CheckAppend(series, sources[i]);
        }

        var columns = new List<ReadOnlySeries>(left.Count);
        for (int i = 0; i < left.Count; i++)
        {
            var series = left[i].Series;
            columns.Add(Series.OperationsFor(series).Append(series, sources[i]));
        }

        return new(ReadOnlyListCollection.CreateUnsafe(columns), frame.Name);
    }

    /// <summary>Copies matching rows in left order, then right order within each left row. Missing keys never match.</summary>
    /// <remarks>Keep the left key and omit the right key. Rename or drop any other overlapping columns first.
    /// A left join keeps unmatched rows once. Use <see cref="FrameColumnExtensions.AllowMissing"/> on right
    /// columns that need a missing value and cannot store NA or NaN.
    /// The relationship applies to all present keys, including unmatched keys. The row limit applies before copying.</remarks>
    /// <exception cref="ArgumentException">A key, comparison, name, relationship or missing representation is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind or relationship is undefined or the limit is negative.</exception>
    /// <exception cref="InvalidOperationException">The row count exceeds the limit or maximum array length.</exception>
    public static ReadOnlyDataFrame Join<T>(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        ColumnRef<T> leftKey, ColumnRef<T> rightKey, JoinKind kind, JoinRelationship relationship, int maxRows)
        where T : IEquatable<T> =>
        left.JoinWithPositions(right, leftKey, rightKey, kind, relationship, maxRows).Frame;

    /// <summary>Joins two frames and returns both source positions for each output row. A missing right position is -1.</summary>
    /// <inheritdoc cref="Join{T}"/>
    public static FrameJoin JoinWithPositions<T>(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        ColumnRef<T> leftKey, ColumnRef<T> rightKey, JoinKind kind, JoinRelationship relationship, int maxRows)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(leftKey);
        ArgumentNullException.ThrowIfNull(rightKey);
        return left.JoinWithPositions(right, [(leftKey, rightKey)], kind, relationship, maxRows);
    }

    /// <summary>Copies matching rows in left order, then right order, using one or more pairs of key columns.</summary>
    /// <remarks>Each pair must agree on type and comparison rules. Each column can occur once on its side.
    /// A row with any missing key part never matches or counts as a duplicate. The relationship applies to
    /// complete keys on both sides, even unmatched ones. The result keeps all left columns and omits all right keys.
    /// A left join keeps each unmatched row once. Use <see cref="FrameColumnExtensions.AllowMissing"/> on right
    /// columns that would otherwise have no way to represent a gap. Checks the row limit before copying.</remarks>
    /// <exception cref="ArgumentException">A key, comparison, name, relationship or missing representation is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind or relationship is undefined or the limit is negative.</exception>
    /// <exception cref="InvalidOperationException">The row count exceeds the limit or maximum array length.</exception>
    public static ReadOnlyDataFrame Join(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        (ColumnRef Left, ColumnRef Right)[] keys, JoinKind kind, JoinRelationship relationship, int maxRows) =>
        left.JoinWithPositions(right, keys, kind, relationship, maxRows).Frame;

    /// <summary>Joins on one or more pairs and returns both source positions. A missing right position is -1.</summary>
    /// <inheritdoc cref="Join(IReadOnlyDataFrame, IReadOnlyDataFrame, ValueTuple{ColumnRef, ColumnRef}[], JoinKind, JoinRelationship, int)"/>
    public static FrameJoin JoinWithPositions(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        (ColumnRef Left, ColumnRef Right)[] keys, JoinKind kind, JoinRelationship relationship, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Length == 0)
        {
            throw new ArgumentException("Specify at least one pair of key columns.", nameof(keys));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(maxRows);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (!Enum.IsDefined(relationship))
        {
            throw new ArgumentOutOfRangeException(nameof(relationship));
        }

        var a = NamedColumns(left, nameof(left));
        var b = NamedColumns(right, nameof(right));
        var used = new bool[a.Count];
        var omit = new bool[b.Count];
        var parts = new JoinKey[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            var (leftKey, rightKey) = keys[i];
            ArgumentNullException.ThrowIfNull(leftKey, nameof(keys));
            ArgumentNullException.ThrowIfNull(rightKey, nameof(keys));
            if (leftKey.ItemType != rightKey.ItemType)
            {
                throw new ArgumentException($"Key pair {i} must have the same element type on both sides.", nameof(keys));
            }

            int x = a.Require(leftKey, nameof(left));
            int y = b.Require(rightKey, nameof(right));
            if (used[x] || omit[y])
            {
                throw new ArgumentException($"Key pair {i} repeats a column on the same side.", nameof(keys));
            }

            used[x] = true;
            omit[y] = true;
            parts[i] = Series.OperationsFor(a[x].Series).BindJoinKey(a[x].Series, b[y].Series);
        }

        for (int i = 0; i < b.Count; i++)
        {
            if (!omit[i] && a.TryFind(b[i].Name!, out _))
            {
                throw new ArgumentException($"Rename or drop overlapping column '{MessageText.Describe(b[i].Name)}' before joining.", nameof(right));
            }
        }

        var (heads, next, total, gaps) = JoinKey.Count(parts, a.RowCount, b.RowCount, kind, relationship, maxRows);
        if (gaps)
        {
            for (int i = 0; i < b.Count; i++)
            {
                if (!omit[i])
                {
                    Series.OperationsFor(b[i].Series).RequireMissing(b[i].Name!, nameof(right));
                }
            }
        }

        var (leftRows, rightRows) = ExpandMatches(heads, next, total, kind);
        var columns = new List<ReadOnlySeries>(checked(a.Count + (b.Count - keys.Length)));
        for (int i = 0; i < a.Count; i++)
        {
            var series = a[i].Series;
            columns.Add(Series.OperationsFor(series).Copy(series, leftRows, snapshot: false, nameof(left)));
        }

        for (int i = 0; i < b.Count; i++)
        {
            if (!omit[i])
            {
                var series = b[i].Series;
                var operations = Series.OperationsFor(series);
                columns.Add(gaps
                    ? operations.CopyWithGaps(series, rightRows)
                    : operations.Copy(series, rightRows, snapshot: false, nameof(right)));
            }
        }

        return new(new ReadOnlyDataFrame(ReadOnlyListCollection.CreateUnsafe(columns), left.Name), leftRows, rightRows);
    }

    private static FrameColumnIndex NamedColumns(IReadOnlyDataFrame frame, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(frame, parameterName);
        var index = IndexColumns(frame, parameterName);
        for (int i = 0; i < index.Count; i++)
        {
            var name = index[i].Name;
            if (string.IsNullOrWhiteSpace(name) || (index.TryFind(name, out var match) && match.Second is not null))
            {
                throw new ArgumentException($"Give column {i} a unique nonblank name.", parameterName);
            }
        }

        return index;
    }

    internal static JoinMatches CountMatches<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right,
        JoinKind kind, JoinRelationship relationship, int maxRows,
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

            CheckCategory(b, key, i, nameof(right));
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
        long total = 0;
        bool gaps = false;
        for (int i = 0; i < left.Length; i++)
        {
            var key = left[i];
            int head = -1;
            if (!CategorySet.IsMissing(key))
            {
                CheckCategory(a, key, i, nameof(left));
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
            if (head >= 0 || kind == JoinKind.Left)
            {
                gaps |= head < 0;
                total = checked(total + (head < 0 || counts is null ? 1 : counts[head]));
                if (total > maxRows || total > Array.MaxLength)
                {
                    throw new InvalidOperationException($"Join would exceed {Math.Min(maxRows, Array.MaxLength)} rows at left row {i}.");
                }
            }
        }

        return new(heads, next, (int)total, gaps);
    }

    private static ArgumentException Duplicate(string? name, int first, int second, string parameterName)
    {
        var column = name is null ? "" : $" in '{MessageText.Describe(name)}'";
        return new ArgumentException($"Duplicate key{column} at rows {first} and {second}.", parameterName);
    }

    private static (int[] Left, int[] Right) ExpandMatches(int[] heads, int[]? next, int total, JoinKind kind)
    {
        // A left join keeps every row. If the count did not grow, each head is already the right position.
        if (kind == JoinKind.Left && total == heads.Length)
        {
            return (Enumerable.Range(0, total).ToArray(), heads);
        }

        var leftRows = new int[total];
        var rightRows = new int[total];
        int output = 0;
        for (int i = 0; i < heads.Length; i++)
        {
            int row = heads[i];
            if (row < 0 && kind == JoinKind.Inner)
            {
                continue;
            }

            do
            {
                leftRows[output] = i;
                rightRows[output++] = row;
                row = row < 0 || next is null ? -1 : next[row];
            }
            while (row >= 0);
        }

        return (leftRows, rightRows);
    }

    internal static void CheckCategory<T>(IReadOnlyCategorySet<T>? categories, T key, int row, string parameterName)
        where T : IEquatable<T>
    {
        if (categories is { IsEmpty: false } && !categories.Contains(key))
        {
            throw new ArgumentException($"Undeclared category at row {row}.", parameterName);
        }
    }
}
