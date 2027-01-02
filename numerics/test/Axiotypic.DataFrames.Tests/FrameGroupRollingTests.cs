// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.DataFrames;

public sealed class FrameGroupRollingTests
{
    private const double Gap = double.NaN;
    private static readonly ColumnRef<string> s_site = Col.Named<string>("site");
    private static readonly ColumnRef<double> s_score = Col.Named<double>("score");

    private static FrameGroups Group<T>(string[] sites, T[] scores) where T : IEquatable<T> =>
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(scores, "score"))
            .GroupByColumns(s_site);

    private static FrameGroups One<T>(params T[] scores) where T : IEquatable<T> =>
        Group([.. Enumerable.Repeat("A", scores.Length)], scores);

    [Theory]
    [InlineData(1, new[] { 1, 1, 0, 0, 1, 1, 1, 0, 0 })]
    [InlineData(2, new[] { 1, 1, 1, 0, 2, 1, 2, 1, 0 })]
    [InlineData(3, new[] { 1, 1, 1, 0, 2, 2, 2, 2, 0 })]
    [InlineData(4, new[] { 1, 1, 1, 0, 2, 2, 3, 2, 0 })]
    [InlineData(int.MaxValue, new[] { 1, 1, 1, 0, 2, 2, 3, 2, 0 })]
    public void AGapTakesUpARowAndEachGroupHasItsOwnWindows(int window, int[] expected)
    {
        var groups = Group(["A", "B", "A", "C", "B", "A", "A", "B", "C"], [2, 10, Gap, Gap, 12, 4, 8, Gap, Gap]);
        var counts = groups.RollingCountPresent(s_score, window);
        Assert.Equal(expected, counts.ToArray());
        Assert.Equal("score_rolling_present", counts.Name);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(40)]
    [InlineData(1000)]
    public void CountsMatchAScanOfEachWindow(int window)
    {
        const int Rows = 500;
        var random = new Pcg64Dxsm(1657);
        var sites = new string[Rows];
        var visits = new int[Rows];
        var scores = new double[Rows];
        for (int i = 0; i < Rows; i++)
        {
            sites[i] = random.NextInt32(4) is var site and > 0 ? $"S{site}" : null!;
            visits[i] = random.NextInt32(3);
            // One in three is a gap and one in three is a recorded zero.
            scores[i] = random.NextInt32(3) switch { 0 => Gap, 1 => 0, _ => i };
        }

        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(visits, "visit"),
            ReadOnlySeries.Create(scores, "score"));
        var expected = new int[Rows];
        for (int row = 0; row < Rows; row++)
        {
            // Walk back from each row, without the groups under test.
            int covered = 0;
            for (int earlier = row; earlier >= 0 && covered < window; earlier--)
            {
                if (sites[earlier] == sites[row] && visits[earlier] == visits[row])
                {
                    covered++;
                    expected[row] += double.IsNaN(scores[earlier]) ? 0 : 1;
                }
            }
        }

        var groups = frame.GroupByColumns(s_site, Col.Named<int>("visit"));
        Assert.Equal(12, groups.Count);
        Assert.Equal(expected, groups.RollingCountPresent(s_score, window).ToArray());
    }

    [Fact]
    public void EmptyInputSingleRowsAndGroupsWithoutValuesNeedNoSpecialCase()
    {
        Assert.Empty(One<double>().RollingCountPresent(s_score, 3));
        Assert.Equal([1], One(0.0).RollingCountPresent(s_score, 3).ToArray());
        Assert.Equal([0, 0, 0], One(Gap, Gap, Gap).RollingCountPresent(s_score, 2).ToArray());
    }

    [Fact]
    public void MissingKeysShareAWindowOnlyWhenEveryGroupingColumnMatches()
    {
        var participant = Col.Named<string>("participant");
        ReadOnlyDataFrame visits =
        [
            ReadOnlySeries.Create<string>([null!, null!, null!], "participant"),
            ReadOnlySeries.Create(["A", "B", "A"], "site"),
            ReadOnlySeries.Create([2.0, 10, 5], "score"),
        ];
        Assert.Equal([1, 2, 3], visits.GroupByColumns(participant).RollingCountPresent(s_score, 3).ToArray());
        Assert.Equal([1, 1, 2], visits.GroupByColumns(participant, s_site).RollingCountPresent(s_score, 3).ToArray());
    }

    [Fact]
    public void EachTypeUsesItsOwnMissingValue()
    {
        int[] expected = [1, 1, 1];
        Assert.Equal(expected, One("low", null!, "high").RollingCountPresent(Col.Named<string>("score"), 2).ToArray());
        Assert.Equal(expected, One(0f, float.NaN, 1f).RollingCountPresent(Col.Named<float>("score"), 2).ToArray());
        Assert.Equal(expected, One<NaInt<int>>(0, NaInt<int>.Na, 1).RollingCountPresent(Col.Named<NaInt<int>>("score"), 2).ToArray());
        Assert.Equal(expected,
            One<NaValue<decimal>>(0m, default, 1m).RollingCountPresent(Col.Named<NaValue<decimal>>("score"), 2).ToArray());
        Assert.Equal([1, 2, 2], One(0, 0, 0).RollingCountPresent(Col.Named<int>("score"), 2).ToArray());
        Assert.Equal([1, 2, 2], One(0m, 0m, 0m).RollingCountPresent(Col.Named<decimal>("score"), 2).ToArray());
    }

    [Fact]
    public void ACategoricalColumnCanBeCountedAndTheCountsDropItsMetadata()
    {
        var codes = Series.Create([1.0, Gap, 2], "score", CategorySet.CreateOrdered(1.0, 2));
        codes.ValueLabels.Add(1, "low");
        var groups = DataFrame.Create(Series.Create(["A", "A", "A"], "site"), codes).GroupByColumns(s_site);
        var counts = groups.RollingCountPresent(s_score, 2);
        Assert.Equal([1, 1, 1], counts.ToArray());
        Assert.False(counts.IsCategorical);
        Assert.False(counts.HasValueLabels);
    }

    [Fact]
    public void ChangingOnlyTheDatesLeavesTheWindowsUnchanged()
    {
        var day = new DateOnly(2026, 1, 5);
        var close = Count([day, day.AddDays(1), day.AddDays(2), day.AddDays(3)]);
        var irregular = Count([day, day, day.AddDays(400), day.AddDays(401)]);
        Assert.Equal([1, 1, 1, 2], close);
        Assert.Equal(close, irregular);

        static int[] Count(DateOnly[] dates) =>
            ReadOnlyDataFrame.Create(ReadOnlySeries.Create(["A", "A", "A", "A"], "site"), ReadOnlySeries.Create(dates, "date"),
                ReadOnlySeries.Create([1, Gap, 3, 4], "score"))
            .SortRows(Col.Named<DateOnly>("date").Ascending(MissingPlacement.Last))
            .GroupByColumns(s_site).RollingCountPresent(s_score, 2).ToArray();
    }

    [Fact]
    public void TheCallKeepsTheSourceAndTheGroupsAndTheCountsDoNotFollowLaterEdits()
    {
        var scores = Series.Create([1, Gap, 4, 8], "score");
        var groups = DataFrame.Create(Series.Create(["A", "B", "A", "B"], "site"), scores).GroupByColumns(s_site);
        var counts = groups.RollingCountPresent(s_score, 2);
        Assert.Equal([1, Gap, 4, 8], scores.ToArray());
        Assert.Equal([0, 2], groups.Members(0).Indices);
        Assert.Equal([1, 3], groups.Members(1).Indices);
        scores[0] = Gap;
        Assert.Equal([1, 0, 2, 1], counts.ToArray());
    }

    [Fact]
    public void InvalidWindowsAndColumnsAreRejected()
    {
        foreach (int window in new[] { 0, -1, int.MinValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>("window", () => One(1.0).RollingCountPresent(s_score, window));
            Assert.Throws<ArgumentOutOfRangeException>("window", () => One<double>().RollingCountPresent(s_score, window));
        }

        Assert.Throws<ArgumentException>("column", () => One(1).RollingCountPresent(s_score, 1));
        Assert.Throws<ArgumentException>("column", () => One(1.0).RollingCountPresent(Col.Named<double>("unknown"), 1));
        Assert.Throws<ArgumentNullException>("column", () => One(1.0).RollingCountPresent((ColumnRef<double>)null!, 1));
    }
}
