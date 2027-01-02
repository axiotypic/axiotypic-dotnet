// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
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
        var bins = training.Column(age).CreateQuantileBins(4);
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

        var error = Assert.Throws<ArgumentException>("groups", () => visits.CreateQuantileBins(4));
        Assert.Contains("The cuts leave 2 groups with values, not 4", error.Message, StringComparison.Ordinal);

        // The quartiles are 0, 0 and 0.25. No value lies above 0 and at most 0.25, so 0 cannot separate two groups.
        var bins = visits.CreateQuantileBins(4, allowFewer: true);
        Assert.Equal(2, bins.Count);
        Assert.Equal([0.25], bins.Edges);
    }

    [Fact]
    public void ADifferentMethodGivesItsOwnEdges()
    {
        var x = Series.Create([10.0, 20, 30, 40], "x");
        Assert.Equal([25.0], x.CreateQuantileBins(2).Edges);
        Assert.Equal([20.0], x.CreateQuantileBins(2, method: QuantileMethod.InvertedCdf).Edges);
    }

    [Fact]
    public void TheClosedSideDecidesWhereAValueOnAQuantileBelongs()
    {
        var x = Col.Named<double>("x");
        var frame = DataFrame.Create(Series.Create([1.0, 2, 3], "x"));
        Assert.Equal([2, 1], Counts(ClosedSide.Right));
        Assert.Equal([1, 2], Counts(ClosedSide.Left));

        int[] Counts(ClosedSide side) => ((ReadOnlySeries<NaValue<string>>)frame.WithColumn(
            x.Bin(s_group, frame.Column(x).CreateQuantileBins(2, side))).Column(s_group)).CategoryCounts();
    }

    [Fact]
    public void DecimalsWithMissingValuesHaveQuantileGroups()
    {
        var fee = Col.Named<NaValue<decimal>>("fee");
        NaValue<decimal>[] fees = [0.1m, default, 0.2m, 0.3m, 0.4m];
        var frame = DataFrame.Create(Series.Create(fees, name: "fee"));
        var bins = frame.Column(fee).CreateQuantileBins(2, method: QuantileMethod.InvertedCdf);
        Assert.Equal([0.2], bins.Edges);
        Assert.Equal<NaValue<string>>(["0.2 and below", default, "0.2 and below", "over 0.2", "over 0.2"],
            frame.WithColumn(fee.Bin(s_group, bins)).Column(s_group).ToArray());
        Assert.Equal([0.2], Series.Create([0.1m, 0.2m, 0.3m, 0.4m]).CreateQuantileBins(2, method: QuantileMethod.InvertedCdf).Edges);
    }

    // Groups depend only on the order of the values. Numbers that a double can barely tell apart, or cannot, must split in the
    // same way as small whole numbers with the same ties.
    [Theory]
    [InlineData(ClosedSide.Left)]
    [InlineData(ClosedSide.Right)]
    public void NumbersThatAreCloseTogetherSplitLikeSmallOnes(ClosedSide side)
    {
        int[][] samples = [[0, 1], [0, 1, 2], [0, 1, 2, 3], [0, 0, 1, 2, 2, 3], [0, 1, 1, 1, 2, 3, 4], [0, 1, 2, 3, 4, 5, 6, 7, 8, 9]];
        foreach (var method in Enum.GetValues<QuantileMethod>())
        {
            foreach (var sample in samples)
            {
                for (var groups = 2; groups <= sample.Length; groups++)
                {
                    var expected = Split(sample);
                    Assert.Equal(expected, Split([.. sample.Select(static x => (1L << 53) + 1 + (2L * x))]));
                    Assert.Equal(expected, Split([.. sample.Select(static x => (NaInt<long>)(-(1L << 53) - 101 + (2L * x)))]));
                    Assert.Equal(expected, Split([.. sample.Select(static x => (UInt128.One << 100) + 1 + ((UInt128)x << 48))]));
                    Assert.Equal(expected, Split([.. sample.Select(static x => BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1) + x))]));
                    Assert.Equal(expected, Split([.. sample.Select(static x => double.Epsilon * x)]));
                    Assert.Equal(expected, Split([.. sample.Select(static x => 0.1234567890123456789012345678m + (x * 0.00000000000000003m))]));
                    Assert.Equal(expected, Split([.. sample.Select(static x => x * 1e-28m)]));

                    // The number of the group of each value, or null if the quantiles separate nothing.
                    string? Split<T>(T[] values) where T : struct, INumberBase<T>
                    {
                        var x = Col.Named<T>("x");
                        var frame = DataFrame.Create(Series.Create(values, name: "x"));
                        NumericBins bins;
                        try
                        {
                            bins = frame.Column(x).CreateQuantileBins(groups, side, method, allowFewer: true);
                        }
                        catch (ArgumentException error) when (error.Message.StartsWith("The cuts leave every value", StringComparison.Ordinal))
                        {
                            return null;
                        }

                        var column = (ReadOnlySeries<NaValue<string>>)frame.WithColumn(x.Bin(s_group, bins)).Column(s_group);
                        Assert.All(column.CategoryCounts(), static count => Assert.True(count > 0));
                        return string.Join(' ', column.CategoryCodes().ToArray());
                    }
                }
            }
        }
    }

    [Fact]
    public void ALargeWholeNumberOnAQuantileStaysInItsGroup()
    {
        // The method picks 2^53 + 1, which rounds to 2^53.
        long[] values = [0, 9007199254740993, 9007199254741000, 9007199254741001];
        var x = Col.Named<long>("x");
        var frame = DataFrame.Create(Series.Create(values, "x"));
        var bins = frame.Column(x).CreateQuantileBins(2, method: QuantileMethod.InvertedCdf);
        Assert.Equal([9007199254740994], bins.Edges);
        Assert.Equal([2, 2], ((ReadOnlySeries<NaValue<string>>)frame.WithColumn(x.Bin(s_group, bins)).Column(s_group)).CategoryCounts());
    }

    [Fact]
    public void ValuesThatNoDoubleSeparatesAreReported()
    {
        // The doubles nearest to these two are 2^53 and 2^53 + 2.
        var x = Series.Create([9007199254740993, 9007199254740994], "x");
        var error = Assert.Throws<ArgumentException>("series", () => x.CreateQuantileBins(2, allowFewer: true));
        Assert.Contains("between 9007199254740993 and 9007199254740994. An edge is a double, and none separates", error.Message, StringComparison.Ordinal);

        // Closed on the left, an edge equal to the second value separates them.
        Assert.Equal([9007199254740994], x.CreateQuantileBins(2, ClosedSide.Left).Edges);
        Assert.Throws<ArgumentException>("series", () => Series.Create([0.1234567890123456789012345678m, 0.1234567890123456789012345679m]).CreateQuantileBins(2));
    }

    [Fact]
    public void DistinctValuesCanLeaveAGroupEmptyWithoutTies()
    {
        var two = Assert.Throws<ArgumentException>("series", () => Series.Create([1, 2], "x").CreateQuantileBins(2, ClosedSide.Left, QuantileMethod.InvertedCdf));
        Assert.Contains("The cuts leave every value in one group.", two.Message, StringComparison.Ordinal);
        var four = Assert.Throws<ArgumentException>("groups",
            () => Series.Create([1, 2, 3, 4], "x").CreateQuantileBins(4, ClosedSide.Left, QuantileMethod.InvertedCdf));
        Assert.Contains("The cuts leave 3 groups with values, not 4.", four.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidRequestsNameTheirParameter()
    {
        var x = Series.Create([1.0, 2, 3], "x");
        Assert.Throws<ArgumentNullException>("series", () => ((Series<double>)null!).CreateQuantileBins(2));
        Assert.Throws<ArgumentNullException>("series", () => ((Series<NaValue<decimal>>)null!).CreateQuantileBins(2));
        Assert.Throws<ArgumentOutOfRangeException>("groups", () => x.CreateQuantileBins(1));
        Assert.Throws<ArgumentOutOfRangeException>("closed", () => x.CreateQuantileBins(2, (ClosedSide)2));
        Assert.Throws<ArgumentOutOfRangeException>("method", () => x.CreateQuantileBins(2, method: (QuantileMethod)99));
        Assert.Throws<ArgumentException>("groups", () => x.CreateQuantileBins(4));
        Assert.Throws<ArgumentException>("series", () => Series.Create([1.0, 1, 1], "x").CreateQuantileBins(2, allowFewer: true));
        Assert.Throws<ArgumentException>("series",
            () => Series.Create([1.0, double.PositiveInfinity, double.PositiveInfinity], "x").CreateQuantileBins(2));
        Assert.Throws<EmptySequenceException>(() => Series.Create([double.NaN], "x").CreateQuantileBins(2));

        // A character is a number to .NET, but text in a frame.
        Assert.Throws<ArgumentException>("series", () => Series.Create(['a', 'b', 'c'], "x").CreateQuantileBins(2));
    }
}
