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

    /// <summary>Finds the rows with and without a match on each side and counts matching pairs.</summary>
    /// <remarks>Reads only key values. Missing keys never match or count as duplicates. The relationship
    /// applies to all present keys, even unmatched ones. Each selection follows its own input order.
    /// Use <see cref="JoinWithPositions{T}"/> for the actual pairs.</remarks>
    /// <exception cref="ArgumentException">A column name, key, comparison or relationship is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The relationship is undefined.</exception>
    public static KeyReconciliation ReconcileKeys<T>(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        ColumnRef<T> leftKey, ColumnRef<T> rightKey, JoinRelationship relationship)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(leftKey);
        ArgumentNullException.ThrowIfNull(rightKey);
        return left.ReconcileKeys(right, [(leftKey, rightKey)], relationship);
    }

    /// <summary>Finds rows with and without a match using one or more pairs of key columns.</summary>
    /// <remarks>Each pair must agree on type and comparison rules. Each column can occur once on its side.
    /// The relationship applies to complete keys, even unmatched ones. A missing part prevents a match and
    /// excludes the row from duplicate checks. The count includes every matching pair without building the
    /// pairs or reading non-key values. The selections follow their respective input orders.</remarks>
    /// <exception cref="ArgumentException">A column name, key, comparison or relationship is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The relationship is undefined.</exception>
    public static KeyReconciliation ReconcileKeys(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        (ColumnRef Left, ColumnRef Right)[] keys, JoinRelationship relationship)
    {
        RequireKeyPairs(keys);
        var bound = new BoundJoinKeys(left, right, keys, relationship);
        return new(bound.Match(), bound.Right.RowCount);
    }

    /// <summary>Joins rows on a pair of typed columns. Missing keys never match.</summary>
    /// <remarks>Keep the left key name. Rename or drop any other overlapping columns first.
    /// Inner, left and full joins follow left order, then right order within each match. Left and full joins
    /// keep unmatched left rows once. A full join then appends unmatched right rows in input order.
    /// A right join follows right order, then left order within each match. It keeps unmatched right rows in place.
    /// When a right-only row supplies a key, key metadata must agree as for <see cref="AppendRows"/>.
    /// Use <see cref="FrameColumnExtensions.AllowMissing"/> on non-key columns that need a gap and cannot store NA or NaN.
    /// The relationship applies to all present keys, including unmatched keys. The row limit applies before copying.</remarks>
    /// <exception cref="ArgumentException">A key, comparison, name, relationship or missing representation is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind or relationship is undefined or the limit is negative.</exception>
    /// <exception cref="InvalidOperationException">The row count exceeds the limit or maximum array length.</exception>
    public static ReadOnlyDataFrame Join<T>(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        ColumnRef<T> leftKey, ColumnRef<T> rightKey, JoinKind kind, JoinRelationship relationship, int maxRows)
        where T : IEquatable<T> =>
        left.JoinWithPositions(right, leftKey, rightKey, kind, relationship, maxRows).Frame;

    /// <summary>Joins two frames and returns both source positions for each output row. An absent side has position -1.</summary>
    /// <inheritdoc cref="Join{T}"/>
    public static FrameJoin JoinWithPositions<T>(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        ColumnRef<T> leftKey, ColumnRef<T> rightKey, JoinKind kind, JoinRelationship relationship, int maxRows)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(leftKey);
        ArgumentNullException.ThrowIfNull(rightKey);
        return left.JoinWithPositions(right, [(leftKey, rightKey)], kind, relationship, maxRows);
    }

    /// <summary>Joins rows on one or more pairs of key columns.</summary>
    /// <remarks>Each pair must agree on type and comparison rules. Each column can occur once on its side.
    /// A row with any missing key part never matches or counts as a duplicate. The relationship applies to
    /// complete keys on both sides, even unmatched ones. The result keeps all left columns and omits all right keys.
    /// Inner, left and full joins follow left order, then right order within each match. Left and full joins
    /// keep unmatched left rows once. A full join then appends unmatched right rows in input order.
    /// A right join follows right order, then left order within each match. It keeps unmatched right rows in place.
    /// When a right-only row supplies key parts for the left columns, each pair must agree on metadata as for
    /// <see cref="AppendRows"/>. Use <see cref="FrameColumnExtensions.AllowMissing"/> on non-key columns that
    /// cannot store a gap. Checks the row limit before copying.</remarks>
    /// <exception cref="ArgumentException">A key, comparison, name, relationship or missing representation is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind or relationship is undefined or the limit is negative.</exception>
    /// <exception cref="InvalidOperationException">The row count exceeds the limit or maximum array length.</exception>
    public static ReadOnlyDataFrame Join(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        (ColumnRef Left, ColumnRef Right)[] keys, JoinKind kind, JoinRelationship relationship, int maxRows) =>
        left.JoinWithPositions(right, keys, kind, relationship, maxRows).Frame;

    /// <summary>Joins on one or more pairs and returns both source positions. An absent side has position -1.</summary>
    /// <inheritdoc cref="Join(IReadOnlyDataFrame, IReadOnlyDataFrame, ValueTuple{ColumnRef, ColumnRef}[], JoinKind, JoinRelationship, int)"/>
    public static FrameJoin JoinWithPositions(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        (ColumnRef Left, ColumnRef Right)[] keys, JoinKind kind, JoinRelationship relationship, int maxRows)
    {
        RequireKeyPairs(keys);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRows);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        ArgumentNullException.ThrowIfNull(left);
        var bound = new BoundJoinKeys(left, right, keys, relationship);
        var a = bound.Left;
        var b = bound.Right;
        RequireDistinctNames(bound, nameof(right));
        var limit = new JoinRowLimit(kind, Math.Min(maxRows, Array.MaxLength));
        // A full join keeps every right row. Preserve duplicate errors when either side must be unique.
        if (kind == JoinKind.Full && relationship == JoinRelationship.ManyToMany && b.RowCount > limit.MaxRows)
        {
            throw new InvalidOperationException(
                $"The number of right rows ({b.RowCount}) exceeds the full join limit of {limit.MaxRows}.");
        }

        var matches = bound.Match(limit);
        // Right joins count unmatched right rows in place. Only a full join adds rows after the scan.
        var matchedRight = kind == JoinKind.Full ? matches.MatchedLookupRows(b.RowCount) : null;
        int appended = matchedRight.AsSpan().Count(false);
        long total = checked(limit.RowCount(matches.PairCount, matches.UnmatchedCount) + appended);
        if (total > limit.MaxRows)
        {
            throw new InvalidOperationException($"Join would exceed {limit.MaxRows} rows with {appended} unmatched right rows.");
        }

        bool leftGaps = kind == JoinKind.Right ? matches.UnmatchedCount > 0 : appended > 0;
        bool rightGaps = kind is JoinKind.Left or JoinKind.Full && matches.UnmatchedCount > 0;
        if (leftGaps)
        {
            bound.CheckKeyMetadata();
            for (int i = 0; i < a.Count; i++)
            {
                if (bound.LeftKeys[i] is null)
                {
                    Series.OperationsFor(a[i].Series).RequireMissing(a[i].Name!, nameof(left));
                }
            }
        }

        if (rightGaps)
        {
            RequireRightGaps(bound);
        }

        var (rows, lookupRows) = ExpandMatches(matches, checked((int)total), kind, matchedRight);
        var (leftRows, rightRows) = kind == JoinKind.Right ? (lookupRows, rows) : (rows, lookupRows);
        return CopyJoined(bound, leftRows, rightRows, leftGaps, rightGaps, left.Name);
    }

    private static void RequireDistinctNames(BoundJoinKeys bound, string parameterName)
    {
        for (int i = 0; i < bound.Right.Count; i++)
        {
            if (!bound.RightKeys[i] && bound.Left.TryFind(bound.Right[i].Name!, out _))
            {
                throw new ArgumentException(
                    $"Rename or drop overlapping column '{MessageText.Describe(bound.Right[i].Name)}' before joining.", parameterName);
            }
        }
    }

    private static void RequireRightGaps(BoundJoinKeys bound)
    {
        for (int i = 0; i < bound.Right.Count; i++)
        {
            if (!bound.RightKeys[i])
            {
                Series.OperationsFor(bound.Right[i].Series).RequireMissing(bound.Right[i].Name!, "right");
            }
        }
    }

    private static FrameJoin CopyJoined(
        BoundJoinKeys bound, int[] leftRows, int[] rightRows, bool leftGaps, bool rightGaps, string? name)
    {
        var a = bound.Left;
        var b = bound.Right;
        var columns = new List<ReadOnlySeries>(checked(a.Count + b.Count));
        for (int i = 0; i < a.Count; i++)
        {
            var series = a[i].Series;
            if (leftGaps && bound.LeftKeys[i] is { } key)
            {
                columns.Add(key.Copy(leftRows, rightRows));
                continue;
            }

            var operations = Series.OperationsFor(series);
            columns.Add(leftGaps
                ? operations.CopyWithGaps(series, leftRows, "left")
                : operations.Copy(series, leftRows, snapshot: false, "left"));
        }

        for (int i = 0; i < b.Count; i++)
        {
            if (!bound.RightKeys[i])
            {
                var series = b[i].Series;
                var operations = Series.OperationsFor(series);
                columns.Add(rightGaps
                    ? operations.CopyWithGaps(series, rightRows, "right")
                    : operations.Copy(series, rightRows, snapshot: false, "right"));
            }
        }

        return new(new ReadOnlyDataFrame(ReadOnlyListCollection.CreateUnsafe(columns), name), leftRows, rightRows);
    }

    private static void RequireKeyPairs((ColumnRef Left, ColumnRef Right)[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Length == 0)
        {
            throw new ArgumentException("Specify at least one pair of key columns.", nameof(keys));
        }
    }

    internal static FrameColumnIndex NamedColumns(IReadOnlyDataFrame frame, string parameterName)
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

    private static (int[] Rows, int[] LookupRows) ExpandMatches(JoinMatches matches, int total, JoinKind kind,
        ReadOnlySpan<bool> matchedRight)
    {
        var heads = matches.Heads;
        var next = matches.Next;
        // When each row contributes once, its first match is already the lookup position.
        if (kind != JoinKind.Inner && total == heads.Length)
        {
            return (Enumerable.Range(0, total).ToArray(), heads);
        }

        var rows = new int[total];
        var lookupRows = new int[total];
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
                rows[output] = i;
                lookupRows[output++] = row;
                row = row < 0 || next is null ? -1 : next[row];
            }
            while (row >= 0);
        }

        for (int i = 0; i < matchedRight.Length; i++)
        {
            if (!matchedRight[i])
            {
                rows[output] = -1;
                lookupRows[output++] = i;
            }
        }

        return (rows, lookupRows);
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
