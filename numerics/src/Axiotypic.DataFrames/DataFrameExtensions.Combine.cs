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
    /// A left join keeps unmatched rows once. Each right column that needs a missing value must support NA or NaN.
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
        var leftSeries = a.Typed(leftKey, nameof(left));
        var rightSeries = b.Typed(rightKey, nameof(right));
        var omit = b.Require(rightKey, nameof(right));
        for (int i = 0; i < b.Count; i++)
        {
            if (i != omit && a.TryFind(b[i].Name!, out _))
            {
                throw new ArgumentException($"Rename or drop overlapping column '{MessageText.Describe(b[i].Name)}' before joining.", nameof(right));
            }
        }

        var (heads, next, total, gaps) = CountMatches(leftSeries, rightSeries, kind, relationship, maxRows);
        if (gaps)
        {
            for (int i = 0; i < b.Count; i++)
            {
                if (i != omit)
                {
                    Series.OperationsFor(b[i].Series).RequireMissing(b[i].Name!, nameof(right));
                }
            }
        }

        var (leftRows, rightRows) = ExpandMatches(heads, next, total, kind);
        var columns = new List<ReadOnlySeries>(checked(a.Count + b.Count - 1));
        for (int i = 0; i < a.Count; i++)
        {
            var series = a[i].Series;
            columns.Add(Series.OperationsFor(series).Copy(series, leftRows, snapshot: false, nameof(left)));
        }

        for (int i = 0; i < b.Count; i++)
        {
            if (i != omit)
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

    private static (int[] Heads, int[]? Next, int Total, bool Gaps) CountMatches<T>(
        IReadOnlySeries<T> left, IReadOnlySeries<T> right, JoinKind kind, JoinRelationship relationship, int maxRows)
        where T : IEquatable<T>
    {
        var a = FrameSeries<T>.Categories(left, nameof(left));
        var b = FrameSeries<T>.Categories(right, nameof(right));
        FrameSeries<T>.CheckMembership(a, b, right.Name!, nameof(left), nameof(right));
        var rules = FrameKeys.Rules(a, nameof(left));
        var first = FrameKeys.Positions(rules);
        var rightValues = FrameSeries<T>.Values(right, nameof(right));
        bool uniqueRight = relationship is JoinRelationship.OneToOne or JoinRelationship.ManyToOne;
        var next = uniqueRight ? null : new int[rightValues.Length];
        var counts = uniqueRight ? null : new int[rightValues.Length];
        // Prepend to each chain in reverse order. A lookup gives the first row and the whole match count.
        for (int i = rightValues.Length - 1; i >= 0; i--)
        {
            var key = rightValues[i];
            if (CategorySet.IsMissing(key))
            {
                continue;
            }

            CheckCategory(b, key, i, nameof(right));
            if (next is null || counts is null)
            {
                if (!first.TryAdd(key, i))
                {
                    throw new ArgumentException($"Duplicate key in '{MessageText.Describe(right.Name)}' at rows {i} and {first[key]}.", nameof(right));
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
        var leftValues = FrameSeries<T>.Values(left, nameof(left));
        var heads = new int[leftValues.Length];
        long total = 0;
        bool gaps = false;
        for (int i = 0; i < leftValues.Length; i++)
        {
            var key = leftValues[i];
            int head = -1;
            if (!CategorySet.IsMissing(key))
            {
                CheckCategory(a, key, i, nameof(left));
                if (seen is not null && !seen.TryAdd(key, i))
                {
                    throw new ArgumentException($"Duplicate key in '{MessageText.Describe(left.Name)}' at rows {seen[key]} and {i}.", nameof(left));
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

        return (heads, next, (int)total, gaps);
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

    private static void CheckCategory<T>(IReadOnlyCategorySet<T>? categories, T key, int row, string parameterName)
        where T : IEquatable<T>
    {
        if (categories is { IsEmpty: false } && !categories.Contains(key))
        {
            throw new ArgumentException($"Undeclared category at row {row}.", parameterName);
        }
    }
}
