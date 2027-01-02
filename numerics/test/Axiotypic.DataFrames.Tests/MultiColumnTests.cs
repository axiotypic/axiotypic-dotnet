// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed class MultiColumnTests
{
    private static readonly ColumnRef<int> Before = Col.Named<int>("before");
    private static readonly ColumnRef<int> After = Col.Named<int>("after");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");

    private static DataFrame Scores() => [
        Series.Create([5, 6, 4], "before"),
        Series.Create([6, 8, 7], "after"),
        Series.Create(["A", "B", "A"], "site", categories: ["A", "B"]),
    ];

    [Fact]
    public void MapsUseEachRowInOrderAndOwnTheirResults()
    {
        var input = Scores();
        var sites = Assert.IsType<Series<string>>(input[2]);
        sites.ValueLabels.Add("A", "First");
        var seen = new List<int>();
        var result = input.WithColumn(Col.Map(Before, After, "change", (b, a) =>
        {
            seen.Add(b);
            return a - b;
        })).WithColumn(Col.Map(Site, Before, After, "site", (s, b, a) => a - b > 2 ? "other" : s));

        Assert.Equal([5, 6, 4], seen);
        Assert.Equal([1, 2, 3], result.Column<int>("change").ToArray());
        Assert.False(result[2].IsCategorical);
        Assert.False(result[2].HasValueLabels);
        Assert.Equal("A", sites[2]);
        sites[0] = "B";
        Assert.Equal(["A", "B", "other"], result.Column(Site).ToArray());
    }

    [Fact]
    public void ConditionsCanCompareColumnsOrCombineSeparateTests()
    {
        var input = Scores();
        var atA = Site.Matches(s => s == "A");
        var high = After.Matches(a => a > 6);
        Assert.Equal([2], input.SelectRows(atA.And(high)).Indices.ToArray());
        Assert.Equal([0, 1, 2], input.SelectRows(atA.Or(high)).Indices.ToArray());
        Assert.Equal([1], input.SelectRows(atA.Not()).Indices.ToArray());
        Assert.Equal([8, 7], input.FilterRows(Col.Matches(Before, After, (b, a) => a - b >= 2)).Column(After).ToArray());
        var largeGain = Col.Matches(Site, Before, After, (s, b, a) => s == "A" && a - b > 1);
        Assert.Equal([2], input.SelectRows(largeGain).Indices.ToArray());
    }

    [Fact]
    public void NegatingAConditionLeavesUnknownRowsUnknown()
    {
        var hours = Col.Named<double>("hours");
        DataFrame input = [Series.Create([0d, 2, 0, 2, double.NaN], "hours")];
        var above = hours.MatchesNullable(h => double.IsNaN(h) ? null : h > 1, UnknownRowHandling.Discard);
        Assert.Equal([1, 3], input.SelectRows(above).Indices.ToArray());
        Assert.Equal([0, 2], input.SelectRows(above.Not()).Indices.ToArray());
    }

    [Fact]
    public void OnlyAnUnknownFinalResultInvokesThePolicy()
    {
        var input = Scores();
        var atA = Site.Matches(s => s == "A");
        var seen = new List<int>();
        var unknown = Col.MatchesNullable(Before, After, (b, a) =>
        {
            seen.Add(a - b);
            return null;
        });
        var error = Assert.Throws<InvalidOperationException>(() => input.FilterRows(unknown.Or(atA)));
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        Assert.Equal([1, 2], seen);

        var keep = Col.MatchesNullable(Site, Before, After,
            (s, b, a) => s == "B" ? null : a - b > 1, UnknownRowHandling.Keep);
        Assert.Equal([1, 2], input.SelectRows(keep).Indices.ToArray());
        Assert.Equal([1], input.SelectRows(keep.And(atA.Not())).Indices.ToArray());
        Assert.Equal([0, 1], input.SelectRows(atA.Not().Or(keep.Not())).Indices.ToArray());
    }

    [Fact]
    public void CombinedConditionsSkipOnlyDecidedRowsAndEvaluateLeftToRight()
    {
        var input = Scores();
        var calls = new List<int>();
        var left = Before.MatchesNullable(b =>
        {
            calls.Add(b);
            return b == 4 ? null : b == 5;
        });
        var right = After.Matches(a =>
        {
            calls.Add(a);
            return a == 7;
        });

        Assert.Equal([0, 2], input.SelectRows(left.Or(right)).Indices.ToArray());
        Assert.Equal([5, 6, 8, 4, 7], calls);
        calls.Clear();
        Assert.Equal([0], input.SelectRows(left.And(right.Not())).Indices.ToArray());
        Assert.Equal([5, 6, 6, 4, 7], calls);
    }

    [Fact]
    public void OnlyNullableConditionsRequireAgreementOnOnePolicy()
    {
        var plain = Col.Matches(Before, After, (b, a) => a > b);
        var keep = Site.MatchesNullable(_ => null, UnknownRowHandling.Keep);
        var discard = After.MatchesNullable(_ => null, UnknownRowHandling.Discard);
        var reject = Before.MatchesNullable(_ => null);
        Assert.Throws<ArgumentException>("other", () => keep.And(discard));
        Assert.Throws<ArgumentException>("other", () => plain.And(discard).Not().Or(reject));
        Assert.Throws<ArgumentException>("other", () => reject.Or(keep.And(plain)));
        var input = Scores();
        Assert.Equal([0, 1, 2], input.SelectRows(plain.And(keep).And(keep)).Indices.ToArray());
        Assert.Empty(input.SelectRows(discard.And(plain)).Indices);
    }

    [Fact]
    public void EachUseBindsEveryColumnBeforeAnyCallbackEvenOnASkippedBranch()
    {
        var calls = 0;
        var left = Site.Matches(_ =>
        {
            calls++;
            return true;
        });
        var test = Col.Matches(Before, After, (b, a) => a > b);
        var rule = left.Or(test);
        var change = Col.Map(Site, Before, After, "change", (_, b, a) =>
        {
            calls++;
            return a - b;
        });
        var input = Scores();
        Assert.Equal([0, 1, 2], input.SelectRows(rule).Indices.ToArray());
        Assert.Equal(3, calls);
        var missing = input.DropColumns(After);
        var repeated = ReadOnlyDataFrame.Create(missing[0], missing[1], input[1].AsReadOnly(), input[1].AsReadOnly());
        input["after"] = Series.Create([6d, 8, 7]);
        foreach (var invalid in new IReadOnlyDataFrame[] { missing, repeated, input })
        {
            Assert.Throws<ArgumentException>("frame", () => invalid.FilterRows(rule));
            Assert.Throws<ArgumentException>("frame", () => invalid.WithColumn(change));
        }

        Assert.Equal(3, calls);
    }

    [Fact]
    public void AnEmptyFrameStillBindsTheColumnsButCallsNeitherFunction()
    {
        var input = Scores().SliceRows(0, 0);
        var change = Col.Map<int, int, int>(Before, After, "change", (_, _) => throw new InvalidOperationException());
        var condition = Col.Matches(Site, Before, After, (_, _, _) => throw new InvalidOperationException());
        Assert.Empty(input.WithColumn(change).Column<int>("change"));
        Assert.Empty(input.SelectRows(condition).Indices);
        Assert.Throws<ArgumentException>("frame", () => input.DropColumns(After).SelectRows(condition));
    }

    [Fact]
    public void ACallbackExceptionStopsAtThatRow()
    {
        var expected = new InvalidOperationException();
        var calls = 0;
        int Difference(int b, int a) => ++calls == 2 ? throw expected : a - b;

        var input = Scores();
        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() =>
            input.WithColumn(Col.Map(Before, After, "change", Difference))));
        Assert.Equal(2, calls);
        calls = 0;
        Assert.Same(expected, Assert.Throws<InvalidOperationException>(() =>
            input.SelectRows(Col.Matches(Site, Before, After, (_, b, a) => Difference(b, a) > 0))));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void InvalidArgumentsFailWhenTheExpressionIsBuilt()
    {
        Assert.Throws<ArgumentNullException>("first", () => Col.Map<int, int, int>(null!, After, "x", (b, a) => a - b));
        Assert.Throws<ArgumentNullException>("second", () => Col.Matches<int, int>(Before, null!, (b, a) => a < b));
        Assert.Throws<ArgumentNullException>("third", () => Col.MatchesNullable<int, int, string>(Before, After, null!, (_, _, _) => null));
        Assert.Throws<ArgumentException>("name", () => Col.Map(Before, After, " ", (b, a) => a - b));
        Assert.Throws<ArgumentException>(() => Col.Map(Site, Before, After, "x", (_, _, _) => Guid.Empty));
        Assert.Throws<ArgumentNullException>("transform", () => Col.Map<int, int, int>(Before, After, "x", null!));
        Assert.Throws<ArgumentNullException>("predicate", () => Col.Matches(Before, After, null!));
        Assert.Throws<ArgumentNullException>("predicate", () => Col.MatchesNullable(Site, Before, After, null!));
        Assert.Throws<ArgumentOutOfRangeException>("unknown", () => Col.MatchesNullable(Before, After, (_, _) => null, (UnknownRowHandling)42));
        Assert.Throws<ArgumentNullException>("other", () => Site.IsPresent().And(null!));
        Assert.Throws<ArgumentNullException>("other", () => Before.IsPresent().Or(null!));
    }
}
