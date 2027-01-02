// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.DataFrames;

public sealed class FrameGroupFillTests
{
    private const double Gap = double.NaN;
    private static readonly ColumnRef<string> s_site = Col.Named<string>("site");
    private static readonly ColumnRef<double> s_score = Col.Named<double>("score");

    private static FrameGroups Group<T>(string[] sites, T[] scores) where T : IEquatable<T> =>
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(scores, "score"))
            .GroupByColumns(s_site);

    private static FrameGroups Visits() =>
        Group(["A", "B", "A", "C", "B", "A", "A", "B", "C"], [2, Gap, Gap, Gap, 10, Gap, 5, Gap, Gap]);

    [Fact]
    public void ALimitOfOneFillsTheNearestGapOfEachParticipant()
    {
        var forward = Visits().FillForward(s_score, 1);
        Assert.Equal([2, Gap, 2, Gap, 10, Gap, 5, 10, Gap], forward.ToArray());
        Assert.Equal("score_filled_forward", forward.Name);
        var backward = Visits().FillBackward(s_score, 1);
        Assert.Equal([2, 10, Gap, Gap, 10, 5, 5, Gap, Gap], backward.ToArray());
        Assert.Equal("score_filled_backward", backward.Name);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public void ALargerLimitFillsTheWholeRun(int limit)
    {
        Assert.Equal([2, Gap, 2, Gap, 10, 2, 5, 10, Gap], Visits().FillForward(s_score, limit).ToArray());
        Assert.Equal([2, 10, 5, Gap, 10, 5, 5, Gap, Gap], Visits().FillBackward(s_score, limit).ToArray());
    }

    [Fact]
    public void ALimitOfZeroFillsNothingAndANegativeOneIsRejected()
    {
        double[] scores = [2, Gap, Gap, Gap, 10, Gap, 5, Gap, Gap];
        Assert.Equal(scores, Visits().FillForward(s_score, 0).ToArray());
        Assert.Equal(scores, Visits().FillBackward(s_score, 0).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>("limit", () => Visits().FillForward(s_score, -1));
        Assert.Throws<ArgumentOutOfRangeException>("limit", () => Visits().FillBackward(s_score, -1));
        Assert.Throws<ArgumentOutOfRangeException>("limit", () => Group<double>([], []).FillForward(s_score, -1));
    }

    [Fact]
    public void AFilledValueDoesNotStartTheLimitAgain()
    {
        var groups = Group(["A", "A", "A", "A", "A", "A"], [1, Gap, Gap, Gap, 0, Gap]);
        Assert.Equal([1, 1, Gap, Gap, 0, 0], groups.FillForward(s_score, 1).ToArray());
        Assert.Equal([1, Gap, Gap, 0, 0, Gap], groups.FillBackward(s_score, 1).ToArray());
    }

    [Fact]
    public void EmptyAndSingleRowsNeedNoSpecialCase()
    {
        Assert.Empty(Group<double>([], []).FillForward(s_score, 1));
        Assert.Equal([Gap], Group(["A"], [Gap]).FillForward(s_score, 1).ToArray());
        Assert.Equal([3.0], Group(["A"], [3.0]).FillBackward(s_score, 1).ToArray());
    }

    [Fact]
    public void RowsWithAMissingKeyFillEachOther()
    {
        var groups = Group([null!, "A", null!, "A"], [1, Gap, Gap, 4]);
        Assert.Equal([1, Gap, 1, 4], groups.FillForward(s_score, 1).ToArray());
        Assert.Equal([1, 4, Gap, 4], groups.FillBackward(s_score, 1).ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(100)]
    public void FillingMatchesASearchFromEachGap(int limit)
    {
        const int Rows = 400;
        var random = new Pcg64Dxsm(1656);
        var sites = new string[Rows];
        var visits = new int[Rows];
        var scores = new double[Rows];
        for (int i = 0; i < Rows; i++)
        {
            sites[i] = random.NextInt32(4) is var site and > 0 ? $"S{site}" : null!;
            visits[i] = random.NextInt32(3);
            scores[i] = random.NextInt32(3) > 0 ? Gap : random.NextInt32(100);
        }

        var groups = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(visits, "visit"),
            ReadOnlySeries.Create(scores, "score")).GroupByColumns(s_site, Col.Named<int>("visit"));
        var forward = new double[Rows];
        var backward = new double[Rows];
        for (int group = 0; group < groups.Count; group++)
        {
            var rows = groups.Members(group).Indices;
            for (int i = 0; i < rows.Count; i++)
            {
                forward[rows[i]] = Search(rows, i, -1);
                backward[rows[i]] = Search(rows, i, 1);
            }
        }

        Assert.Equal(forward, groups.FillForward(s_score, limit).ToArray());
        Assert.Equal(backward, groups.FillBackward(s_score, limit).ToArray());

        double Search(IReadOnlyList<int> rows, int start, int step)
        {
            for (int distance = 0; distance <= limit; distance++)
            {
                int i = start + (step * distance);
                if (i < 0 || i >= rows.Count)
                {
                    break;
                }

                if (!double.IsNaN(scores[rows[i]]))
                {
                    return scores[rows[i]];
                }
            }

            return Gap;
        }
    }

    [Fact]
    public void AnOrderedCategoryKeepsItsUnusedLevelRulesAndLabelsAfterTheSourceChanges()
    {
        var stage = Col.Named<NaValue<string>>("stage");
        var na = NaValue<string>.Na;
        var stages = Series.Create<NaValue<string>>(["mid", na, na, "low"], "stage",
            CategorySet.CreateOrdered<NaValue<string>>("low", "mid", "unused"));
        stages.ValueLabels.Add("low", "First");
        var groups = DataFrame.Create(Series.Create(["A", "A", "B", "B"], "site"), stages).GroupByColumns(s_site);
        var forward = groups.FillForward(stage, 1);
        var backward = groups.FillBackward(stage, 1);
        stages[0] = "low";
        stages.ValueLabels.Clear();
        stages.Categories.Add("later");
        Assert.Equal<NaValue<string>>(["mid", "mid", na, "low"], forward.ToArray());
        Assert.Equal<NaValue<string>>(["mid", na, "low", "low"], backward.ToArray());
        foreach (var filled in new[] { forward, backward })
        {
            Assert.True(filled.Categories.IsOrdered);
            Assert.Equal<NaValue<string>>(["low", "mid", "unused"], filled.Categories.ToArray());
            Assert.Equal("First", filled.ValueLabels["low"]);
        }
    }

    [Fact]
    public void AFilledCategoryKeepsItsComparisonRules()
    {
        var key = Col.Named<NaValue<string>>("key");
        var ignoreCase = EqualityComparer<NaValue<string>>.Create(
            static (x, y) => x.IsNa == y.IsNa && (x.IsNa || x.Value.Equals(y.Value, StringComparison.OrdinalIgnoreCase)),
            static value => value.IsNa ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(value.Value));
        var levels = CategorySet.Create(new HashSet<NaValue<string>>(["Yes", "No"], ignoreCase));
        var frame = DataFrame.Create(Series.Create(["A", "A", "A"], "site"),
            Series.Create<NaValue<string>>(["YES", NaValue<string>.Na, "no"], "key", levels));
        var filled = frame.GroupByColumns(s_site).FillForward(key, 1);
        Assert.Equal<NaValue<string>>(["YES", "YES", "no"], filled.ToArray());
        Assert.Contains("yEs", filled.Categories);
    }

    [Theory]
    [InlineData("low")]
    [InlineData("LOW")]
    public void ASetThatHidesItsComparerIsRejectedUntilTheCallerSuppliesIt(string value)
    {
        var stage = Col.Named<string>("stage");
        var levels = new HashSet<string>(["low"], StringComparer.OrdinalIgnoreCase);
        var view = new System.Collections.ObjectModel.ReadOnlySet<string>(levels);
        var hidden = Stages(ReadOnlyCategorySet.Create(view));
        foreach (int limit in new[] { 0, 1 })
        {
            var error = Assert.Throws<ArgumentException>("column", () => hidden.FillForward(stage, limit));
            Assert.Contains("Supply a comparer", error.Message, StringComparison.Ordinal);
            Assert.Throws<ArgumentException>("column", () => hidden.FillBackward(stage, limit));
        }

        var supplied = Stages(ReadOnlyCategorySet.Create(view, levels.Comparer));
        foreach (var filled in new[] { supplied.FillForward(stage, 0), supplied.FillBackward(stage, 0) })
        {
            Assert.Equal([value], filled.ToArray());
            Assert.Contains("LOW", filled.Categories);
        }

        FrameGroups Stages(ReadOnlyCategorySet<string> categories) =>
            ReadOnlyDataFrame.Create(ReadOnlySeries.Create(["A"], "site"), ReadOnlySeries.Create([value], "stage", categories))
                .GroupByColumns(s_site);
    }

    [Fact]
    public void EveryKindOfColumnCanBeFilledAndOneWithoutGapsIsCopied()
    {
        string[] sites = ["A", "A"];
        var day = new DateOnly(2024, 2, 29);
        Assert.Equal(["x", "x"], Group<string>(sites, ["x", null!]).FillForward(Col.Named<string>("score"), 1).ToArray());
        Assert.Equal<NaValue<DateOnly>>([day, day], Group<NaValue<DateOnly>>(sites, [day, default]).FillForward(Col.Named<NaValue<DateOnly>>("score"), 1).ToArray());
        Assert.Equal<NaInt<int>>([0, 0], Group<NaInt<int>>(sites, [0, NaInt<int>.Na]).FillForward(Col.Named<NaInt<int>>("score"), 1).ToArray());
        Assert.Equal<NaValue<decimal>>([1.20m, 1.20m], Group<NaValue<decimal>>(sites, [default, 1.20m]).FillBackward(Col.Named<NaValue<decimal>>("score"), 1).ToArray());
        Assert.Equal([1, 2], Group(sites, [1, 2]).FillForward(Col.Named<int>("score"), 1).ToArray());
        Assert.Throws<ArgumentException>("column", () => Group(sites, [1, 2]).FillForward(s_score, 1));
        Assert.Throws<ArgumentNullException>("column", () => Group(sites, [1, 2]).FillForward<int>(null!, 1));
    }
}
