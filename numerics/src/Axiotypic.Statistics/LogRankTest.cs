// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// The log-rank test, which compares how long groups of people go without an event when some were last seen before they
/// had one.
/// </summary>
/// <remarks>
/// <para>
/// The null hypothesis is that at every time, people still at risk have the same chance of an event in every group. A
/// small p-value is evidence against that. It does not say which groups differ or by how much. Compare their
/// <see cref="SurvivalCurve"/>s for that.
/// </para>
/// <para>
/// The test is most likely to detect a difference if one group has the higher rate of events throughout. If the curves
/// cross, early and late differences can cancel, and a large p-value does not show that the groups are alike.
/// </para>
/// <para>
/// The people must be independent, so do not use the test for matched pairs. It assumes that in every group, people who
/// leave early have the same prospects as those who stay.
/// </para>
/// </remarks>
public static class LogRankTest
{
    // StratifiedTable.GeneralAssociation accepts 1,024 contrasts, one fewer than the groups.
    private const int MostGroups = 1025;

    /// <summary>Tests whether independent groups have the same rate of events at every time.</summary>
    /// <remarks>
    /// <para>
    /// Each event time gives a table of the people still at risk, with a row for each group and columns for people with and
    /// without an event then. <see cref="StratifiedTable.GeneralAssociation"/> adds up the differences between the events
    /// in each group and those expected if the groups shared one rate. Someone last seen at the time of an event still
    /// counts as at risk then. A group with nobody left no longer affects the result.
    /// </para>
    /// <para>
    /// The p-value uses a chi-squared distribution with one degree of freedom fewer than the number of groups. This is an
    /// approximation, which can be poor if there are few events. The memory needed grows with the number of different
    /// event times multiplied by the number of groups.
    /// </para>
    /// </remarks>
    /// <param name="times">
    /// For each person, the time of the event or the time when they were last seen without one. All times start from zero
    /// for that person, such as their enrollment. They can be in any order.
    /// </param>
    /// <param name="hadEvent">
    /// For each person in the same order, whether the event happened at that time. False means that they were last seen
    /// without one.
    /// </param>
    /// <param name="groups">
    /// For each person in the same order, the group. Equal values mean the same group. Null, NA and NaN mean that the group
    /// is missing. Leave such people out.
    /// </param>
    /// <returns>
    /// The statistic, its degrees of freedom and the p-value. The statistic and the p-value are NaN if there are no events,
    /// if a group has nobody left at the first event, or if everyone still at risk has the first event at the same time.
    /// </returns>
    /// <exception cref="EmptySequenceException">There are no people.</exception>
    /// <exception cref="NumericsArgumentException">
    /// The lengths differ, a time is negative, missing or infinite, a group is missing, or there are fewer than 2 or more
    /// than 1,025 groups.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// int[] times = [6, 7, 10, 13, 16, 22, 1, 3, 5, 8, 11, 12];
    /// bool[] relapsed = [true, true, false, true, false, false, true, true, true, true, true, false];
    /// string[] arms = ["new", "new", "new", "new", "new", "new", "old", "old", "old", "old", "old", "old"];
    /// var test = LogRankTest.IndependentSamples(times, relapsed, arms);
    /// double statistic = test.Statistic; // 2.65
    /// double p = test.PValue;            // 0.104
    /// </code>
    /// </example>
    public static TableTestResult IndependentSamples<T, TGroup>(
        ReadOnlySpan<T> times, ReadOnlySpan<bool> hadEvent, ReadOnlySpan<TGroup> groups)
        where T : struct, INumberBase<T>
        where TGroup : notnull
    {
        using var timeBuffer = new PooledBuffer<double>(times.Length);
        using var orderBuffer = new PooledBuffer<int>(times.Length);
        using var groupBuffer = new PooledBuffer<int>(times.Length);
        var sorted = timeBuffer.Values;
        var order = orderBuffer.Values;
        var groupOf = groupBuffer.Values;
        SurvivalCurve.CopyTimes(times, hadEvent, sorted);
        var atRisk = NumberGroups(groups, groupOf);

        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        sorted.Sort(order);
        return Test(sorted, order, hadEvent, groupOf, atRisk);
    }

    private static TableTestResult Test(ReadOnlySpan<double> sorted, ReadOnlySpan<int> order,
        ReadOnlySpan<bool> hadEvent, ReadOnlySpan<int> groupOf, int[] atRisk)
    {
        var undefined = new TableTestResult(double.NaN, atRisk.Length - 1);
        var tables = new List<TwoWayTable>();
        var counts = new int[2 * atRisk.Length];
        var start = 0;
        while (start < sorted.Length)
        {
            var end = SurvivalCurve.EndOfTie(sorted, start);
            var people = order[start..end];
            Array.Clear(counts);
            var events = 0;
            foreach (var person in people)
            {
                if (hadEvent[person])
                {
                    counts[2 * groupOf[person]]++;
                    events++;
                }
            }

            if (events > 0)
            {
                // The result is undefined if a group is empty from the first event on. Rounding in many tables could hide that.
                if (tables.Count == 0 && atRisk.Contains(0))
                {
                    return undefined;
                }

                for (var group = 0; group < atRisk.Length; group++)
                {
                    counts[(2 * group) + 1] = atRisk[group] - counts[2 * group];
                }

                tables.Add(TwoWayTable.Analyze(counts, atRisk.Length, 2));
            }

            foreach (var person in people)
            {
                atRisk[groupOf[person]]--;
            }

            start = end;
        }

        // If everyone at risk has the first event at once, the covariance is exactly zero and the result is NaN.
        return tables.Count == 0 ? undefined : StratifiedTable.GeneralAssociation(CollectionsMarshal.AsSpan(tables));
    }

    // Numbers the groups in the order that they first appear, and returns the size of each.
    private static int[] NumberGroups<TGroup>(ReadOnlySpan<TGroup> groups, Span<int> groupOf)
        where TGroup : notnull
    {
        if (groups.Length != groupOf.Length)
        {
            throw new NumericsArgumentException("Give the group of each person.", nameof(groups));
        }

        var numbers = new Dictionary<TGroup, int>(SeededEqualityComparer<TGroup>.Instance);
        var sizes = new List<int>();
        for (var i = 0; i < groups.Length; i++)
        {
            if (CategorySet.IsMissing(groups[i]))
            {
                throw new NumericsArgumentException($"The group at position {i} is missing.", nameof(groups));
            }

            ref var number = ref CollectionsMarshal.GetValueRefOrAddDefault(numbers, groups[i], out var exists);
            if (!exists)
            {
                number = sizes.Count;
                sizes.Add(0);
            }

            groupOf[i] = number;
            sizes[number]++;
        }

        return sizes.Count switch
        {
            < 2 => throw new NumericsArgumentException("The test needs at least two groups.", nameof(groups)),
            > MostGroups => throw new NumericsArgumentException($"The test takes up to {MostGroups} groups.", nameof(groups)),
            _ => [.. sizes],
        };
    }
}
