// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public static partial class DataFrameExtensions
{
    /// <summary>
    /// Joins each left row to the latest right row at or before its time, such as each visit to the most recent reading.
    /// </summary>
    /// <param name="left">The rows to keep, such as visits.</param>
    /// <param name="right">The rows to look up, such as readings.</param>
    /// <param name="times">The time column on each side, of <see cref="DateTimeOffset"/> or
    /// <see cref="NaValue{T}"/> of it. The two sides can differ.</param>
    /// <param name="keys">Pairs of columns that must be equal, such as the participant. An empty array puts all rows on
    /// one timeline.</param>
    /// <param name="exactTimes">Whether a right row at the same instant can match.</param>
    /// <param name="maxAge">The longest time from a right row to the left row. A right row of exactly this age can match.
    /// <see cref="TimeSpan.MaxValue"/> sets no limit.</param>
    /// <param name="maxRows">The most rows to return. The result has one row for each left row.</param>
    /// <returns>The joined frame and the source positions of its rows. A left row without a match has right position -1.</returns>
    /// <remarks>
    /// Present times must not go back within a group on either side, though groups may alternate. Times compare as
    /// instants, so their offsets can differ. If several right rows share the latest instant, the last one in input order
    /// matches. Several left rows can match one right row. A row with a missing time or key part never matches.
    /// <para>
    /// The result keeps every left row once, in input order. It has the left columns followed by the right columns without
    /// the right keys. The right time stays, so that you can check its age. A match can hold a missing measurement. To skip
    /// those rows, drop them before joining. The right position tells such a match from a left row with no match.
    /// </para>
    /// <para>
    /// Each key pair must agree on type and comparison rules. Rename or drop any other overlapping columns first. If a left
    /// row has no match, every right column except the keys needs a type that can store a gap, including the time. Use
    /// <see cref="FrameColumnExtensions.AllowMissing"/> to convert it.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">A column, key, comparison, name or missing representation is invalid, or times go
    /// back within a group.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="exactTimes"/> is undefined, or
    /// <paramref name="maxAge"/> or <paramref name="maxRows"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">The left frame has more rows than <paramref name="maxRows"/> or
    /// the maximum array length.</exception>
    public static FrameJoin JoinAsOf(this IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        (ColumnRef Left, ColumnRef Right) times, (ColumnRef Left, ColumnRef Right)[] keys, ExactTimeHandling exactTimes,
        TimeSpan maxAge, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(keys);
        AsOfMatches.RequireInstants(times.Left, nameof(times));
        AsOfMatches.RequireInstants(times.Right, nameof(times));
        if (!Enum.IsDefined(exactTimes))
        {
            throw new ArgumentOutOfRangeException(nameof(exactTimes));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxAge, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRows);
        var bound = new BoundJoinKeys(left, right, keys, JoinRelationship.ManyToMany);
        int leftTime = bound.Left.Require(times.Left, nameof(left));
        int rightTime = bound.Right.Require(times.Right, nameof(right));
        if (bound.LeftKeys[leftTime] is not null || bound.RightKeys[rightTime])
        {
            throw new ArgumentException("A time column cannot also be a key.", nameof(keys));
        }

        RequireDistinctNames(bound, nameof(right));
        // Each left row needs a position in an array.
        int limit = Math.Min(maxRows, Array.MaxLength);
        if (bound.Left.RowCount > limit)
        {
            throw new InvalidOperationException($"Join would exceed {limit} rows at left row {limit}.");
        }

        var (leftGroups, rightGroups) = bound.Encode();
        var matches = AsOfMatches.Find(AsOfMatches.Instants(bound.Left[leftTime].Series, nameof(left)), leftGroups,
            AsOfMatches.Instants(bound.Right[rightTime].Series, nameof(right)), rightGroups, exactTimes, maxAge);
        bool gaps = matches.AsSpan().Contains(-1);
        if (gaps)
        {
            RequireRightGaps(bound);
        }

        return CopyJoined(bound, [.. Enumerable.Range(0, matches.Length)], matches, leftGaps: false, gaps, left.Name);
    }
}
