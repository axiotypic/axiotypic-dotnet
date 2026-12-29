// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class AllowMissingTests
{
    private static ColumnRef<string> Site => Col.Named<string>("site");
    private static ColumnRef<string> Region => Col.Named<string>("region");
    private static ReadOnlyDataFrame Sites => [ReadOnlySeries.Create(["A", "C"], "site")];

    [Fact]
    public void AnUnrepresentableGapNamesTheColumnAndTheConversion()
    {
        ReadOnlyDataFrame right = [ReadOnlySeries.Create(["A"], "site"), ReadOnlySeries.Create(["North"], "region")];
        var error = Assert.Throws<ArgumentException>("right", () =>
            Sites.Join(right, Site, Site, JoinKind.Left, JoinRelationship.ManyToOne, 2));
        Assert.Contains("region", error.Message, StringComparison.Ordinal);
        Assert.Contains("AllowMissing", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALeftJoinKeepsTextCountsAndFlagsAndFillsOnlyTheGap()
    {
        ReadOnlyDataFrame right =
        [
            ReadOnlySeries.Create(["A"], "site"),
            ReadOnlySeries.Create(["North"], "region"),
            ReadOnlySeries.Create([0], "count"),
            ReadOnlySeries.Create([false], "open"),
        ];
        var lookup = right.WithColumn(Region.AllowMissing())
            .WithColumn(Col.Named<int>("count").AllowMissing())
            .WithColumn(Col.Named<bool>("open").AllowMissing());
        var joined = Sites.Join(lookup, Site, Site, JoinKind.Left, JoinRelationship.ManyToOne, 2);
        Assert.Equal<NaValue<string>>(["North", NaValue<string>.Na], joined.Column<NaValue<string>>("region"));
        Assert.Equal<NaInt<int>>([0, NaInt<int>.Na], joined.Column<NaInt<int>>("count"));
        Assert.Equal<NaValue<bool>>([false, NaValue<bool>.Na], joined.Column<NaValue<bool>>("open"));
        Assert.Equal("North", right.Column(Region)[0]);
    }

    [Fact]
    public void TheCopyKeepsAnUnusedLevelInDeclaredOrderAndItsLabel()
    {
        var region = Series.Create(["North"], "region", CategorySet.CreateOrdered("South", "North"));
        region.ValueLabels.Add("South", "Southern region");
        var right = DataFrame.Create(Series.Create(["A"], "site"), region);
        var lookup = right.WithColumn(Region.AllowMissing());
        region.ValueLabels.Clear();
        region.Categories.Add("East");
        var joined = Sites.Join(lookup, Site, Site, JoinKind.Left, JoinRelationship.ManyToOne, 2);
        var result = Assert.IsType<ReadOnlySeries<NaValue<string>>>(joined[1]);
        Assert.True(result.IsOrdinal);
        Assert.Equal<NaValue<string>>(["South", "North"], result.Categories);
        Assert.Equal("Southern region", result.ValueLabels["South"]);
    }

    [Fact]
    public void ConvertedCategoriesKeepTheirComparisonRulesEvenOnAnotherFrame()
    {
        var regions = CategorySet.Create(new HashSet<string>(["North", "South"], StringComparer.OrdinalIgnoreCase));
        var sorted = CategorySet.Create(new SortedSet<string>(["North"], StringComparer.OrdinalIgnoreCase));
        var left = DataFrame.Create(Series.Create(["South", "north"], "region", regions)).WithColumn(Region.AllowMissing());
        var right = DataFrame.Create(Series.Create(["NORTH"], "region", sorted)).WithColumn(Region.AllowMissing());
        var key = Col.Named<NaValue<string>>("region");
        var match = left.JoinWithPositions(right, key, key, JoinKind.Inner, JoinRelationship.OneToOne, 1);
        Assert.Equal([1], match.LeftRows);
        Assert.Equal([0], match.RightRows);
        Assert.Equal("north", left.SortRows(key.Ascending(MissingPlacement.Last)).Column(key)[0].Value);
    }

    [Fact]
    public void ReservedIntegersCannotBecomeMissingInCellsLevelsOrLabels()
    {
        var count = Col.Named<int>("count");
        var cell = Series.Create([int.MaxValue], "count");
        var unused = Series.Create([0], "count", CategorySet.CreateOrdered(0, int.MaxValue));
        var labeled = Series.Create([0], "count");
        labeled.ValueLabels.Add(int.MaxValue, "maximum");
        foreach (var series in new[] { cell, unused, labeled })
        {
            var frame = DataFrame.Create(series);
            var error = Assert.Throws<OverflowException>(() => frame.WithColumn(count.AllowMissing()));
            Assert.Contains("count", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AColumnThatAlreadyAllowsMissingKeepsItsTypeAndValues()
    {
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([double.NaN, 1d], "fee"),
            ReadOnlySeries.Create<NaInt<int>>([1, NaInt<int>.Na], "count"),
            ReadOnlySeries.Create<string>([null!, ""], "region"),
        ];
        var fee = Col.Named<double>("fee");
        var count = Col.Named<NaInt<int>>("count");
        var result = frame.WithColumn(fee.AllowMissing()).WithColumn(count.AllowMissing()).WithColumn(Region.AllowMissing());
        Assert.Equal([double.NaN, 1d], result.Column(fee).ToArray());
        Assert.Equal<NaInt<int>>([1, NaInt<int>.Na], result.Column(count));
        Assert.Equal<NaValue<string>>([NaValue<string>.Na, ""], result.Column<NaValue<string>>("region"));
    }
}
