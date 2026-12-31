// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class CategoricalResponseSpecTests
{
    private static readonly TableAxis Choice = TableAxis.Create<string>("choice", ["bus", "car", "walk"]);
    private static readonly TableAxis Region = TableAxis.Create<string>("region", ["north", "south"]);
    private static readonly TableAxis Age = TableAxis.Create<int>("age", [20, 40, 60]);

    [Fact]
    public void RowsKeepTheirLabelsTheContinuousPredictorAndEmptyProfiles()
    {
        // No one walks and the second profile has no trials.
        var response = Response.Multinomial([[4, 1, 0], [0, 0, 0], [2, 5, 0]]);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("distance", [0.5, 1.5, 4]).Build();
        var spec = CategoricalResponseSpec.Create(Choice, response, design);

        Assert.Same(Choice, spec.Classes);
        Assert.Same(response, spec.Response);
        Assert.Same(design, spec.Design);
        Assert.Empty(spec.ProfileAxes);
        Assert.Equal([5, 0, 7], spec.Response.Trials.ToArray());
    }

    [Fact]
    public void C15AClassAxisInsideTheTableGivesAll24ProfileTotals()
    {
        var r = TableAxis.Create<int>("r", [0, 1]);
        var s = TableAxis.Create<int>("s", [0, 1]);
        var o = TableAxis.Create<string>("o", ["yes", "no", "undecided"]);
        var a = TableAxis.Create<int>("a", [1, 2, 3, 4, 5, 6]);
        long[] counts =
        [
            12, 36, 35, 15, 10, 29, 35, 12, 34, 6, 14, 21, 35, 38, 29, 22, 16, 21,
            27, 18, 29, 27, 22, 22, 13, 1, 2, 6, 22, 26, 19, 24, 6, 32, 18, 6,
            22, 38, 5, 34, 0, 3, 4, 14, 39, 28, 0, 30, 32, 16, 0, 8, 0, 25,
            37, 11, 27, 18, 28, 8, 11, 4, 27, 0, 19, 38, 0, 20, 26, 39, 31, 30,
        ];
        var table = CountTable.Create([r, s, o, a], counts);
        var spec = CategoricalResponseSpec.FromTable(table, o, Intercept(24));

        Assert.Equal([r, s, a], spec.ProfileAxes);
        Assert.Equal(
            [82, 86, 98, 43, 40, 71, 59, 43, 37, 65, 62, 54, 58, 68, 44, 70, 0, 58, 48, 35, 80, 57, 78, 76],
            spec.Response.Trials.ToArray());
        // The profile r = 0, s = 1, a = 3 is row 0 * 12 + 1 * 6 + 2.
        Assert.Equal([29, 2, 6], spec.Response.Counts.Slice(8 * 3, 3).ToArray());
        for (var cell = 0; cell < counts.Length; cell++)
        {
            var row = cell / 18 * 6 + cell % 6;
            Assert.Equal(counts[cell], spec.Response.Counts[row * 3 + cell / 6 % 3]);
        }
    }

    [Fact]
    public void ATableWithOnlyClassesIsOneProfile()
    {
        var spec = CategoricalResponseSpec.FromTable(CountTable.Create([Choice], [2, 3, 5]), Choice, Intercept(1));
        Assert.Empty(spec.ProfileAxes);
        Assert.Equal([2, 3, 5], spec.Response.Counts.ToArray());
        Assert.Equal([10], spec.Response.Trials.ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void MovingTheClassAxisKeepsTheProfilesAndTheirPredictorsInOrder(int position)
    {
        var year = TableAxis.Create<int>("year", [2020]);
        var table = CountTable.Create([Age, year, Region, Choice], Enumerable.Range(1, 18).Select(i => (long)i).ToArray());
        List<TableAxis> axes = [Age, year, Region];
        axes.Insert(position, Choice);
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical<string>("region", ["north", "south", "north", "south", "north", "south"], ["south", "north"])
            .Continuous<int>("year", [2020, 2020, 2020, 2020, 2020, 2020]).Build();

        var spec = CategoricalResponseSpec.FromTable(table.Reorder(axes.ToArray()), Choice, design);

        Assert.Equal([Age, year, Region], spec.ProfileAxes);
        Assert.Equal(Enumerable.Range(1, 18), spec.Response.Counts.ToArray());
        Assert.Equal([6, 15, 24, 33, 42, 51], spec.Response.Trials.ToArray());
    }

    [Fact]
    public void TheTableSuppliesTheClassLabel()
    {
        var labeled = TableAxis.Create<string>("choice", ["bus", "car", "walk"], "Way to work");
        var spec = CategoricalResponseSpec.FromTable(CountTable.Create([labeled], [2, 3, 5]), Choice, Intercept(1));
        Assert.Same(labeled, spec.Classes);
    }

    [Fact]
    public void EachProfileTotalMustFitInInt32ButTheirSumNeedNot()
    {
        const long max = int.MaxValue;
        var fits = CountTable.Create([Region, Choice], [max, 0, 0, max - 1, 1, 0]);
        Assert.Equal([int.MaxValue, int.MaxValue],
            CategoricalResponseSpec.FromTable(fits, Choice, Intercept(2)).Response.Trials.ToArray());

        // The low 32 bits of 2^32 are zero, so an unchecked conversion would lose the whole count.
        long[][] tooLarge = [[1, 0, 0, max + 1, 0, 0], [1, 0, 0, 1L << 32, 0, 0], [1, 0, 0, max, 0, 1]];
        foreach (var counts in tooLarge)
        {
            var table = CountTable.Create([Region, Choice], counts);
            var error = Assert.Throws<ArgumentException>("table",
                () => CategoricalResponseSpec.FromTable(table, Choice, Intercept(2)));
            Assert.Contains("profile 1", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnImpossibleClassIsRefusedInsteadOfReadAsAnObservedZero()
    {
        var support = CellMask.Create([true, true, true, true, true, false]);
        var table = CountTable.Create([Region, Choice], [1, 2, 3, 4, 5, 0], support);
        var error = Assert.Throws<ArgumentException>("table",
            () => CategoricalResponseSpec.FromTable(table, Choice, Intercept(2)));
        Assert.Contains("Cell 5", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheClassAxisMustMatchTheTableAndHaveTwoClasses()
    {
        var table = CountTable.Create([Region, Choice], new long[6]);
        var reversed = TableAxis.Create<string>("choice", ["walk", "car", "bus"]);
        Assert.Throws<ArgumentException>("classes", () => CategoricalResponseSpec.FromTable(table, Age, Intercept(2)));
        Assert.Throws<ArgumentException>("classes", () => CategoricalResponseSpec.FromTable(table, reversed, Intercept(2)));

        var only = TableAxis.Create<string>("only", ["yes"]);
        var single = CountTable.Create([Region, only], [1, 2]);
        Assert.Throws<ArgumentException>("classes", () => CategoricalResponseSpec.FromTable(single, only, Intercept(2)));
    }

    [Fact]
    public void TheShapesMustAgreeAndTheClassesCannotPredictThemselves()
    {
        var response = Response.Multinomial([[1, 2, 3], [4, 5, 6]]);
        Assert.Throws<ArgumentException>("response", () => CategoricalResponseSpec.Create(Region, response, Intercept(2)));
        Assert.Throws<ArgumentException>("design", () => CategoricalResponseSpec.Create(Choice, response, Intercept(3)));

        var leaked = new DesignMatrixBuilder().Intercept().Continuous<double>("choice", [0, 1]).Build();
        Assert.Throws<ArgumentException>("design", () => CategoricalResponseSpec.Create(Choice, response, leaked));

        var table = CountTable.Create([Region, Choice], [1, 2, 3, 4, 5, 6]);
        Assert.Throws<ArgumentException>("design", () => CategoricalResponseSpec.FromTable(table, Choice, Intercept(6)));
        Assert.Throws<ArgumentException>("design", () => CategoricalResponseSpec.FromTable(table, Choice, leaked));
    }

    [Fact]
    public void PredictorsNamedAfterAnAxisMustFollowTheProfileOrder()
    {
        // The class axis comes between the two profile axes. Age varies fastest within a region.
        var table = CountTable.Create([Region, Choice, Age], Enumerable.Range(1, 18).Select(i => (long)i).ToArray());
        string[] regions = ["north", "north", "north", "south", "south", "south"];
        int[] ages = [20, 40, 60, 20, 40, 60];
        var spec = CategoricalResponseSpec.FromTable(table, Choice, Design(regions, ages));
        Assert.Equal([1, 4, 7, 2, 5, 8], spec.Response.Counts[..6].ToArray());

        // These rows put the region fastest, as a caller might by mistake.
        string[] swappedRegions = ["north", "south", "north", "south", "north", "south"];
        int[] swappedAges = [20, 20, 40, 40, 60, 60];
        Assert.Throws<ArgumentException>("design",
            () => CategoricalResponseSpec.FromTable(table, Choice, Design(swappedRegions, ages)));
        Assert.Throws<ArgumentException>("design",
            () => CategoricalResponseSpec.FromTable(table, Choice, Design(regions, swappedAges)));

        // The same values in another type are a conflict. A different name is not compared.
        var other = new DesignMatrixBuilder().Continuous<double>("age", [20, 40, 60, 20, 40, 60]).Build();
        Assert.Throws<ArgumentException>("design", () => CategoricalResponseSpec.FromTable(table, Choice, other));
        var renamed = new DesignMatrixBuilder().Continuous<double>("midpoint", [60, 40, 20, 20, 40, 60]).Build();
        Assert.Same(renamed, CategoricalResponseSpec.FromTable(table, Choice, renamed).Design);

        static DesignMatrix Design(string[] regions, int[] ages) => new DesignMatrixBuilder().Intercept()
            .Categorical<string>("region", regions, ["north", "south"], Coding.Sum())
            .Continuous<int>("age", ages, Center.Mean, Scale.SampleStandardDeviation).Build();
    }

    [Fact]
    public void AFactorThatMergesTwoAxisKeysCannotHideSwappedRows()
    {
        // This factor ignores case, so "A" and "a" have the same columns in either order.
        var site = TableAxis.Create<string>("site", ["A", "a", "B"]);
        var table = CountTable.Create([site, Choice], [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        foreach (var keys in new string[][] { ["a", "A", "B"], ["A", "a", "B"] })
        {
            var design = new DesignMatrixBuilder().Intercept()
                .Categorical<string>("site", keys, ["A", "B"], comparer: StringComparer.OrdinalIgnoreCase).Build();
            var error = Assert.Throws<ArgumentException>("design",
                () => CategoricalResponseSpec.FromTable(table, Choice, design));
            Assert.Contains("'A' and 'a'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void NumbersThatRoundToOneValueCannotHideSwappedRows()
    {
        // A double cannot hold 2^53 + 1. Centering at 1 also rounds away the difference between two tiny numbers.
        const long large = 1L << 53;
        Refuse<long>([large, large + 1], [large + 1, large], Center.At(0));
        Refuse<double>([1e-300, 2e-300], [2e-300, 1e-300], Center.At(1));

        // Neighboring values that a double can hold are distinct.
        var code = TableAxis.Create<long>("code", [large - 1, large]);
        var fits = new DesignMatrixBuilder().Intercept().Continuous<long>("code", [large - 1, large]).Build();
        Assert.Same(fits, CategoricalResponseSpec.FromTable(CountTable.Create([code, Choice], new long[6]), Choice, fits).Design);

        static void Refuse<T>(T[] keys, T[] swapped, Center center) where T : struct, INumberBase<T>
        {
            var table = CountTable.Create([TableAxis.Create("code", keys), Choice], [1, 2, 3, 4, 5, 6]);
            foreach (var rows in new[] { keys, swapped })
            {
                var design = new DesignMatrixBuilder().Intercept().Continuous<T>("code", rows, center).Build();
                Assert.Throws<ArgumentException>("design", () => CategoricalResponseSpec.FromTable(table, Choice, design));
            }
        }
    }

    [Fact]
    public void ALargeTableAllocatesLittleBesidesItsCounts()
    {
        var row = TableAxis.Create("row", Enumerable.Range(0, 64).ToArray());
        var column = TableAxis.Create("column", Enumerable.Range(0, 256).ToArray());
        var answer = TableAxis.Create<string>("answer", ["yes", "no"]);
        var table = CountTable.Create([row, column, answer], new long[64 * 256 * 2]);
        var design = Intercept(64 * 256);

        // One Int32 per cell and one per profile take 196,608 bytes.
        Assert.InRange(AllocationCounter.Allocated(() => CategoricalResponseSpec.FromTable(table, answer, design)), 196_608, 200_000);
    }

    [Fact]
    public void CheckingTwoPredictorsNeedsAtMostOneBufferOfProfileCodes()
    {
        const int profiles = 64 * 256;
        var row = TableAxis.Create("row", Enumerable.Range(0, 64).ToArray());
        var column = TableAxis.Create("column", Enumerable.Range(0, 256).ToArray());
        var answer = TableAxis.Create<string>("answer", ["yes", "no"]);
        var table = CountTable.Create([row, answer, column], new long[profiles * 2]);
        var design = new DesignMatrixBuilder()
            .Continuous<int>("row", Enumerable.Range(0, profiles).Select(i => i / 256).ToArray())
            .Continuous<int>("column", Enumerable.Range(0, profiles).Select(i => i % 256).ToArray()).Build();

        // Two counts, one total and at most one scratch code per profile, plus space for the level lookups.
        var bytes = AllocationCounter.Allocated(() => CategoricalResponseSpec.FromTable(table, answer, design));
        Assert.InRange(bytes, 3 * profiles * sizeof(int), 4 * profiles * sizeof(int) + 32_768);
    }

    private static DesignMatrix Intercept(int rows) => new DesignMatrixBuilder(rows).Intercept().Build();
}
