// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class QuantileBinsTests
{
    private static readonly ColumnRef<NaValue<string>> s_group = Col.Named<NaValue<string>>("group");

    [Fact]
    public void GroupsFromTrainingDataTakeNewValuesBeyondItsRange()
    {
        var age = Col.Named<NaInt<int>>("age");
        NaInt<int>[] ages = [23, 31, 45, NaInt<int>.Na, 18, 62, 37, 29, 54, 41, 70, 33, 26];
        var training = DataFrame.Create(Series.Create(ages, "age"));

        // Linear quantiles of the twelve sorted ages: 26 + 0.75 × 3, 33 + 0.5 × 4 and 45 + 0.25 × 9.
        var bins = training.Column(age).QuantileBins(4);
        Assert.Equal([28.25, 35, 47.25], bins.Edges);
        Assert.Equal<NaValue<string>>(["28.25 and below", "over 28.25 to 35", "over 35 to 47.25", "over 47.25"], bins.Categories.ToArray());

        var grouped = (ReadOnlySeries<NaValue<string>>)training.WithColumn(age.Bin(s_group, bins)).Column(s_group);
        Assert.Equal([3, 3, 3, 3], grouped.CategoryCounts());
        Assert.True(grouped[3].IsNa);

        var later = DataFrame.Create(Series.Create<NaInt<int>>([90, 2], "age")).WithColumn(age.Bin(s_group, bins.WithNames("Q1", "Q2", "Q3", "Q4")));
        Assert.Equal<NaValue<string>>(["Q4", "Q1"], later.Column(s_group).ToArray());
    }

    [Fact]
    public void RepeatedQuantilesAreReportedAndOptionallyAccepted()
    {
        var visits = Series.Create([0, 0, 0, 0, 0, 0, 1, 2], "visits");

        var error = Assert.Throws<ArgumentException>("groups", () => visits.QuantileBins(4));
        Assert.Contains("The values give 2 groups and not 4", error.Message, StringComparison.Ordinal);

        // The quartiles are 0, 0 and 0.25. No value lies above 0 and at most 0.25, so 0 cannot separate two groups.
        var bins = visits.QuantileBins(4, allowFewer: true);
        Assert.Equal(2, bins.Count);
        Assert.Equal([0.25], bins.Edges);
    }

    [Fact]
    public void ADifferentMethodGivesItsOwnEdges()
    {
        var x = Series.Create([10.0, 20, 30, 40], "x");
        Assert.Equal([25.0], x.QuantileBins(2).Edges);
        Assert.Equal([20.0], x.QuantileBins(2, method: QuantileMethod.InvertedCdf).Edges);
    }

    [Fact]
    public void TheClosedSideDecidesWhereAValueOnAQuantileBelongs()
    {
        var x = Col.Named<double>("x");
        var frame = DataFrame.Create(Series.Create([1.0, 2, 3], "x"));
        Assert.Equal([2, 1], Counts(ClosedSide.Right));
        Assert.Equal([1, 2], Counts(ClosedSide.Left));

        int[] Counts(ClosedSide side) => ((ReadOnlySeries<NaValue<string>>)frame.WithColumn(
            x.Bin(s_group, frame.Column(x).QuantileBins(2, side))).Column(s_group)).CategoryCounts();
    }

    [Fact]
    public void DecimalsWithMissingValuesHaveQuantileGroups()
    {
        var fee = Col.Named<NaValue<decimal>>("fee");
        NaValue<decimal>[] fees = [0.1m, default, 0.2m, 0.3m, 0.4m];
        var frame = DataFrame.Create(Series.Create(fees, name: "fee"));
        var bins = frame.Column(fee).QuantileBins(2, method: QuantileMethod.InvertedCdf);
        Assert.Equal([0.2], bins.Edges);
        Assert.Equal<NaValue<string>>(["0.2 and below", default, "0.2 and below", "over 0.2", "over 0.2"],
            frame.WithColumn(fee.Bin(s_group, bins)).Column(s_group).ToArray());
        Assert.Equal([0.2], Series.Create([0.1m, 0.2m, 0.3m, 0.4m]).QuantileBins(2, method: QuantileMethod.InvertedCdf).Edges);
    }

    [Fact]
    public void InvalidRequestsNameTheirParameter()
    {
        var x = Series.Create([1.0, 2, 3], "x");
        Assert.Throws<ArgumentNullException>("series", () => ((Series<double>)null!).QuantileBins(2));
        Assert.Throws<ArgumentNullException>("series", () => ((Series<NaValue<decimal>>)null!).QuantileBins(2));
        Assert.Throws<ArgumentOutOfRangeException>("groups", () => x.QuantileBins(1));
        Assert.Throws<ArgumentOutOfRangeException>("closed", () => x.QuantileBins(2, (ClosedSide)2));
        Assert.Throws<ArgumentOutOfRangeException>("method", () => x.QuantileBins(2, method: (QuantileMethod)99));
        Assert.Throws<ArgumentException>("groups", () => x.QuantileBins(4));
        Assert.Throws<ArgumentException>("series", () => Series.Create([1.0, 1, 1], "x").QuantileBins(2, allowFewer: true));
        Assert.Throws<ArgumentException>("series",
            () => Series.Create([1.0, double.PositiveInfinity, double.PositiveInfinity], "x").QuantileBins(2));
        Assert.Throws<EmptySequenceException>(() => Series.Create([double.NaN], "x").QuantileBins(2));
    }
}
