// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

// Both sides are in time order within each group, so one position per group moves forward through the right rows.
// The work is proportional to the number of rows, apart from hashing the keys.
internal static class AsOfMatches
{
    // UtcTicks is never negative.
    private const long NoTime = -1;

    /// <summary>Checks that a column holds instants, before any value is read.</summary>
    internal static void RequireInstants(ColumnRef column, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(column, parameterName);
        if (column.ItemType != typeof(DateTimeOffset) && column.ItemType != typeof(NaValue<DateTimeOffset>))
        {
            throw new ArgumentException(
                $"Time column '{MessageText.Describe(column.Name)}' must hold DateTimeOffset or NaValue<DateTimeOffset> values.",
                parameterName);
        }
    }

    /// <summary>Gets the instants as UTC ticks, with -1 for a missing time.</summary>
    internal static long[] Instants(IReadOnlySeries series, string parameterName)
    {
        if (series is IReadOnlySeries<DateTimeOffset> plain)
        {
            return Convert(FrameSeries<DateTimeOffset>.Values(plain, parameterName), static time => time.UtcTicks);
        }

        var values = FrameSeries<NaValue<DateTimeOffset>>.Values((IReadOnlySeries<NaValue<DateTimeOffset>>)series, parameterName);
        return Convert(values, static time => time.HasValue ? time.Value.UtcTicks : NoTime);

        static long[] Convert<T>(ReadOnlySpan<T> values, Func<T, long> ticks)
        {
            var result = new long[values.Length];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = ticks(values[i]);
            }

            return result;
        }
    }

    /// <summary>
    /// Gets the right position for each left row, or -1. It is the last right row, in input order, at the latest instant
    /// that is early enough and not too old. Group codes are shared by both sides. A row with a missing code or time never
    /// matches and has no place in the order.
    /// </summary>
    /// <exception cref="ArgumentException">Times go back within a group.</exception>
    internal static int[] Find(ReadOnlySpan<long> leftTimes, ReadOnlySpan<NaInt<int>> leftGroups,
        ReadOnlySpan<long> rightTimes, ReadOnlySpan<NaInt<int>> rightGroups, ExactTimes exactTimes, TimeSpan maxAge)
    {
        int groups = Math.Max(CountGroups(leftGroups), CountGroups(rightGroups));
        CheckOrder(leftTimes, leftGroups, groups, "left");
        CheckOrder(rightTimes, rightGroups, groups, "right");

        // List the right rows of each group together, in input order.
        var ends = new int[groups + 1];
        for (int row = 0; row < rightTimes.Length; row++)
        {
            if (CanMatch(rightTimes, rightGroups, row))
            {
                ends[(int)rightGroups[row] + 1]++;
            }
        }

        for (int group = 0; group < groups; group++)
        {
            ends[group + 1] += ends[group];
        }

        // Filling the list moves each start to the end of its group, which is the start of the next one.
        var starts = ends.AsSpan(0, groups).ToArray();
        var members = new int[ends[groups]];
        var fill = starts.AsSpan().ToArray();
        for (int row = 0; row < rightTimes.Length; row++)
        {
            if (CanMatch(rightTimes, rightGroups, row))
            {
                members[fill[(int)rightGroups[row]]++] = row;
            }
        }

        // Every right row of a group before its position is early enough for the current left row.
        var positions = starts.AsSpan().ToArray();
        var result = new int[leftTimes.Length];
        for (int row = 0; row < result.Length; row++)
        {
            result[row] = -1;
            if (!CanMatch(leftTimes, leftGroups, row))
            {
                continue;
            }

            int group = (int)leftGroups[row];
            long time = leftTimes[row];
            long latest = exactTimes == ExactTimes.Include ? time : time - 1;
            ref int position = ref positions[group];
            while (position < ends[group + 1] && rightTimes[members[position]] <= latest)
            {
                position++;
            }

            if (position > starts[group] && time - rightTimes[members[position - 1]] <= maxAge.Ticks)
            {
                result[row] = members[position - 1];
            }
        }

        return result;
    }

    private static bool CanMatch(ReadOnlySpan<long> times, ReadOnlySpan<NaInt<int>> groups, int row) =>
        times[row] != NoTime && !groups[row].IsNa;

    private static int CountGroups(ReadOnlySpan<NaInt<int>> groups)
    {
        int count = 0;
        foreach (var group in groups)
        {
            count = group.IsNa ? count : Math.Max(count, (int)group + 1);
        }

        return count;
    }

    private static void CheckOrder(ReadOnlySpan<long> times, ReadOnlySpan<NaInt<int>> codes, int groups, string side)
    {
        var previous = new int[groups];
        Array.Fill(previous, -1);
        for (int row = 0; row < times.Length; row++)
        {
            if (!CanMatch(times, codes, row))
            {
                continue;
            }

            ref int last = ref previous[(int)codes[row]];
            if (last >= 0 && times[row] < times[last])
            {
                throw new ArgumentException(
                    $"The {side} times go back from row {last} to row {row}. Sort each group by time first.", side);
            }

            last = row;
        }
    }
}
