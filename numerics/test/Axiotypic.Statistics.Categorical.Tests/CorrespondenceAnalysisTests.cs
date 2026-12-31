// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Categorical.Tests.ExactMap;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class CorrespondenceAnalysisTests
{
    private static readonly long[] News = [110, 30, 50, 10, 60, 90, 110, 40, 30, 130, 30, 60];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Tables => [nameof(Distinct), nameof(Tied), nameof(OneDimension), nameof(TiedPair)];

    internal static ExactMap Find(string name) => name switch
    {
        nameof(Distinct) => Distinct,
        nameof(Tied) => Tied,
        nameof(OneDimension) => OneDimension,
        _ => TiedPair
    };

    [Theory]
    [MemberData(nameof(Tables))]
    public void C49ATableMadeFromFractionsGivesThemBack(string name)
    {
        var exact = Find(name);
        var analysis = Fit(exact.Table());
        var rank = exact.SingularValues.Length;
        Assert.Equal(rank, analysis.Rank);
        Assert.Equal(Math.Min(exact.RowCount, exact.ColumnCount) - 1, analysis.SingularValues.Length);
        for (var k = 0; k < analysis.SingularValues.Length; k++)
            Near(k < rank ? exact.SingularValues[k] : 0, analysis.SingularValues[k]);
        Near(exact.Inertia, analysis.TotalInertia);
        Near(exact.Inertia, analysis.RetainedInertia);

        Check(exact.RowVectors, analysis.Rows);
        Check(exact.ColumnVectors, analysis.Columns);

        // The two sides share each sign. A turn of two dimensions with one singular value also applies to both.
        foreach (var (_, group) in exact.Groups())
        {
            for (var row = 0; row < exact.RowCount; row++)
            {
                for (var column = 0; column < exact.ColumnCount; column++)
                {
                    Near(group.Sum(k => Standard(exact.RowVectors, row, k) * Standard(exact.ColumnVectors, column, k)),
                        group.Sum(k => analysis.Rows.Standard[row, k] * analysis.Columns.Standard[column, k]));
                }
            }
        }

        void Check(int[][] vectors, Coordinates points)
        {
            var levels = vectors[0].Length;
            foreach (var matrix in new[] { points.Standard, points.Principal, points.Contributions, points.SquaredCosines })
                Assert.Equal((levels, rank), (matrix.RowCount, matrix.ColumnCount));

            for (var level = 0; level < levels; level++)
            {
                Near(Mass(vectors, level), points.Masses[level]);
                Near(exact.SquaredDistance(vectors, level), points.SquaredDistances[level]);
                foreach (var (value, group) in exact.Groups())
                {
                    // These products do not depend on the signs, or on how two dimensions with one singular value are turned.
                    for (var other = 0; other < levels; other++)
                    {
                        var expected = group.Sum(k => Standard(vectors, level, k) * Standard(vectors, other, k));
                        Near(expected, group.Sum(k => points.Standard[level, k] * points.Standard[other, k]));
                        Near(value * value * expected, group.Sum(k => points.Principal[level, k] * points.Principal[other, k]));
                    }

                    Near(group.Sum(k => Contribution(vectors, level, k)), group.Sum(k => points.Contributions[level, k]));
                    Near(group.Sum(k => Square(value * Standard(vectors, level, k))) / exact.SquaredDistance(vectors, level),
                        group.Sum(k => points.SquaredCosines[level, k]));
                }
            }
        }
    }

    [Fact]
    public void TheGuidesTableAgreesWithFiftyDigitArithmetic()
    {
        var analysis = Fit(CreateTable(3, 4, News));
        Near(0.45818028857118092, analysis.SingularValues[0]);
        Near(0.21892409863665635, analysis.SingularValues[1]);
        Near(538921.0 / 2090000, analysis.TotalInertia);
        Check(analysis.Rows,
            [-0.65771756789735384, -0.18176518297086974, -0.0053676882459033161, 0.26811390027557489, 0.53261528021296705,
                -0.17632453395399407],
            [0.549509005074878, 0.18382432825845533, 5.489866161449468e-5, 0.59994510133838551, 0.4504360962635075,
                0.21623057040315916],
            [0.9290455680605172, 0.070954431939482798, 0.00040064698037182976, 0.99959935301962817, 0.9012281897540923,
                0.098771810245907696]);
        Check(analysis.Columns,
            [-0.61867060599516167, -0.2100516157461766, 0.42800066848373319, -0.077559188865520763, -0.20099954597273353,
                0.36336875986929433, 0.49930788920834917, -0.06945403645045829],
            [0.48619993274899651, 0.24548990892543743, 0.29086725816163052, 0.041836767505245386, 0.048753936523799577,
                0.69791152542290108, 0.17417887256557339, 0.014761798146416106],
            [0.8966402781198725, 0.1033597218801275, 0.96820598426280381, 0.031794015737196194, 0.23429229093541289,
                0.76570770906458711, 0.98101829448160481, 0.018981705518395195]);

        void Check(Coordinates points, double[] principal, double[] contributions, double[] cosines)
        {
            for (var index = 0; index < principal.Length; index++)
            {
                var (level, k) = (index / 2, index % 2);
                // The reference has a negative first coordinate for the first row, and a positive second one for the second.
                var sign = k == 0 ? -Math.Sign(analysis.Rows.Principal[0, 0]) : Math.Sign(analysis.Rows.Principal[1, 1]);
                Near(principal[index], sign * points.Principal[level, k]);
                Near(contributions[index], points.Contributions[level, k]);
                Near(cosines[index], points.SquaredCosines[level, k]);
            }
        }
    }

    [Fact]
    public void DistancesAreThoseOfTheProfiles()
    {
        // Rows 0 and 2 of the exact table are √(90/49) apart.
        var exact = Fit(Distinct.Table()).Rows.Principal;
        Near(90.0 / 49, Distance(exact, 0, 2));

        var table = CreateTable(3, 4, News);
        var analysis = Fit(table);
        for (var first = 0; first < 4; first++)
        {
            for (var second = 0; second < 4; second++)
            {
                if (first < 3 && second < 3)
                {
                    Near(Enumerable.Range(0, 4).Sum(j => Square(Share(first, j, 4, 0) - Share(second, j, 4, 0)) / Column(j)),
                        Distance(analysis.Rows.Principal, first, second));
                }

                Near(Enumerable.Range(0, 3).Sum(i => Square(Share(i, first, 3, 1) - Share(i, second, 3, 1)) / Row(i)),
                    Distance(analysis.Columns.Principal, first, second));
            }
        }

        // With one dimension left out, no distance is larger.
        var line = Fit(table, new MapOptions { MaxDimensions = 1 });
        Assert.True(Distance(line.Rows.Principal, 0, 1) < Distance(analysis.Rows.Principal, 0, 1));

        double Share(int row, int column, int width, int axis) => News[row * 4 + column] / Enumerable.Range(0, width)
            .Sum(k => (double)(axis == 0 ? News[row * 4 + k] : News[k * 4 + column]));
        double Row(int row) => Enumerable.Range(0, 4).Sum(j => News[row * 4 + j]) / 750.0;
        double Column(int column) => Enumerable.Range(0, 3).Sum(i => News[i * 4 + column]) / 750.0;
        static double Distance(ReadOnlyNumericMatrix<double> points, int first, int second)
        {
            var sum = 0.0;
            for (var k = 0; k < points.ColumnCount; k++)
                sum += Square(points[first, k] - points[second, k]);
            return sum;
        }
    }

    [Fact]
    public void EachPointIsTheWeightedAverageOfTheOtherSide()
    {
        var analysis = Fit(CreateTable(3, 4, News));
        double[] rows = [200, 300, 250], columns = [200, 250, 190, 110];
        for (var k = 0; k < 2; k++)
        {
            for (var i = 0; i < 3; i++)
            {
                Near(Enumerable.Range(0, 4).Sum(j => News[i * 4 + j] / rows[i] * analysis.Columns.Standard[j, k]),
                    analysis.Rows.Principal[i, k]);
            }

            for (var j = 0; j < 4; j++)
            {
                Near(Enumerable.Range(0, 3).Sum(i => News[i * 4 + j] / columns[j] * analysis.Rows.Standard[i, k]),
                    analysis.Columns.Principal[j, k]);
            }

            Near(0, Enumerable.Range(0, 3).Sum(i => rows[i] * analysis.Rows.Standard[i, k]));
            Near(0, Enumerable.Range(0, 4).Sum(j => columns[j] * analysis.Columns.Standard[j, k]));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(int.MaxValue)]
    public void LeavingOutDimensionsKeepsTheOthers(int most)
    {
        var exact = TiedPair;
        var full = Fit(exact.Table());
        var part = Fit(exact.Table(), new MapOptions { MaxDimensions = most });
        var kept = Math.Min(most, 3);
        Assert.Equal(full.SingularValues, part.SingularValues);
        Assert.Equal((full.Rank, full.TotalInertia), (part.Rank, part.TotalInertia));
        Near(exact.SingularValues.Take(kept).Sum(Square), part.RetainedInertia);
        Assert.Equal(full.Rows.SquaredDistances, part.Rows.SquaredDistances);
        foreach (var (all, some) in new[] { (full.Rows, part.Rows), (full.Columns, part.Columns) })
        {
            Same(all.Standard, some.Standard);
            Same(all.Principal, some.Principal);
            Same(all.Contributions, some.Contributions);
            Same(all.SquaredCosines, some.SquaredCosines);
        }

        void Same(ReadOnlyNumericMatrix<double> all, ReadOnlyNumericMatrix<double> some)
        {
            Assert.Equal((all.RowCount, kept), (some.RowCount, some.ColumnCount));
            for (var level = 0; level < all.RowCount; level++)
            {
                for (var k = 0; k < kept; k++)
                    Near(all[level, k], some[level, k]);
            }
        }
    }

    [Fact]
    public void ExchangingTheAxesExchangesTheSides()
    {
        var table = TiedPair.Table();
        var analysis = Fit(table);
        var turned = Fit(table.Reorder(table.Axes[1], table.Axes[0]));
        Assert.Same(table.Axes[1], turned.Table.Axes[0]);
        for (var level = 0; level < 4; level++)
        {
            Near(analysis.Rows.SquaredDistances[level], turned.Columns.SquaredDistances[level]);
            Near(analysis.Columns.Masses[level], turned.Rows.Masses[level]);
            Near(Math.Abs(analysis.Rows.Principal[level, 0]), Math.Abs(turned.Columns.Principal[level, 0]));
            Near(Math.Abs(analysis.Columns.Principal[level, 0]), Math.Abs(turned.Rows.Principal[level, 0]));
        }
    }

    [Fact]
    public void AnEmptyLevelIsRefusedOrKeepsItsPlace()
    {
        // The exact table with an empty second row and an empty last column.
        long[] counts = [35, 32, 60, 48, 0, 0, 0, 0, 0, 0, 8, 68, 192, 432, 0, 20, 152, 0, 528, 0];
        var table = CreateTable(4, 5, counts);
        Refuse("Row 1 has no counts", table);
        Refuse("Column 4 has no counts", CreateTable(3, 5, [.. counts[..5], .. counts[10..]]));

        var analysis = Fit(table, new MapOptions { OmitEmptyLevels = true });
        Assert.Equal(2, analysis.Rank);
        Assert.Equal(2, analysis.SingularValues.Length);
        Near(Distinct.Inertia, analysis.TotalInertia);
        Check(Distinct.RowVectors, analysis.Rows, [0, -1, 1, 2]);
        Check(Distinct.ColumnVectors, analysis.Columns, [0, 1, 2, 3, -1]);

        static void Check(int[][] vectors, Coordinates points, int[] source)
        {
            Assert.Equal((source.Length, 2), (points.Principal.RowCount, points.Principal.ColumnCount));
            for (var level = 0; level < source.Length; level++)
            {
                if (source[level] < 0)
                {
                    Assert.Equal((0, double.NaN), (points.Masses[level], points.SquaredDistances[level]));
                    for (var k = 0; k < 2; k++)
                    {
                        Assert.Equal((double.NaN, double.NaN, 0, double.NaN), (points.Standard[level, k],
                            points.Principal[level, k], points.Contributions[level, k], points.SquaredCosines[level, k]));
                    }

                    continue;
                }

                Near(Mass(vectors, source[level]), points.Masses[level]);
                Near(Distinct.SquaredDistance(vectors, source[level]), points.SquaredDistances[level]);
                for (var k = 0; k < 2; k++)
                {
                    Near(Math.Abs(Standard(vectors, source[level], k)), Math.Abs(points.Standard[level, k]));
                    Near(Contribution(vectors, source[level], k), points.Contributions[level, k]);
                }
            }
        }
    }

    [Fact]
    public void IndependentCountsHaveNoDimensions()
    {
        // The counts are products of (2, 5, 3) and (3, 1, 7), times 10⁹.
        long[] counts = [6, 2, 14, 15, 5, 35, 9, 3, 21];
        var analysis = Fit(CreateTable(3, 3, Array.ConvertAll(counts, value => value * 1_000_000_000)));
        Assert.Equal((0, 0, 0), (analysis.Rank, analysis.TotalInertia, analysis.RetainedInertia));
        Assert.Equal([0, 0], analysis.SingularValues);
        Assert.Equal([0, 0, 0], analysis.Rows.SquaredDistances);
        Assert.Equal((3, 0), (analysis.Rows.Principal.RowCount, analysis.Rows.Principal.ColumnCount));
        Near(0.5, analysis.Rows.Masses[1]);

        // One row with counts is its own average.
        var single = Fit(CreateTable(2, 3, [4, 1, 7, 0, 0, 0]), new MapOptions { OmitEmptyLevels = true });
        Assert.Equal((0, 0, 0), (single.Rank, single.SingularValues.Length, single.TotalInertia));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALevelWithTheAverageProfileHasNoDirection(bool turn)
    {
        // The last column is the sum of the others.
        var table = CreateTable(3, 4, [7, 1, 2, 10, 3, 9, 1, 13, 2, 4, 8, 14]);
        var analysis = Fit(turn ? table.Reorder(table.Axes[1], table.Axes[0]) : table);
        var points = turn ? analysis.Rows : analysis.Columns;
        Assert.Equal(2, analysis.Rank);
        Assert.Equal(0, points.SquaredDistances[3]);
        for (var k = 0; k < 2; k++)
        {
            Near(0, points.Principal[3, k]);
            Assert.Equal(double.NaN, points.SquaredCosines[3, k]);
        }

        Near(1, points.SquaredCosines[0, 0] + points.SquaredCosines[0, 1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALevelNearTheAverageKeepsItsDigits(bool turn)
    {
        // The last column differs from the average by one count in 2 × 10¹². With one dimension, every squared cosine is 1.
        const long Unit = 1_000_000_000_000;
        var table = CreateTable(2, 3, [3 * Unit, Unit, 2 * Unit + 1, Unit, 3 * Unit, 2 * Unit - 1]);
        var analysis = Fit(turn ? table.Reorder(table.Axes[1], table.Axes[0]) : table);
        var points = turn ? analysis.Rows : analysis.Columns;
        Assert.Equal(1.111111111111111e-25, points.SquaredDistances[2], 1e-33);
        for (var level = 0; level < 3; level++)
            Near(1, points.SquaredCosines[level, 0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ADimensionNearlyAsSmallAsRoundingKeepsItsWeightedMeans(int firstLevel)
    {
        int[] order = [firstLevel, (firstLevel + 1) % 3, (firstLevel + 2) % 3];

        // All margins are 6m. The first vector is (1, -1, 0) / √2 with a singular value of 1 / 3. The second is
        // (1, 1, -2) / √6 with 1 / m.
        const long M = 10_000_000_000_000;
        long[] counts = [3 * M + 1, M + 1, 2 * M - 2, M + 1, 3 * M + 1, 2 * M - 2, 2 * M - 2, 2 * M - 2, 2 * M + 4];
        long[] ordered = [.. order.SelectMany(i => order.Select(j => counts[i * 3 + j]))];
        var analysis = Fit(CreateTable(3, 3, ordered));
        Assert.Equal(2, analysis.Rank);
        Near(1.0 / 3, analysis.SingularValues[0]);
        Assert.Equal(1e-13, analysis.SingularValues[1], 1e-16);
        double[][] standard = [[Math.Sqrt(1.5), -Math.Sqrt(1.5), 0], [Math.Sqrt(0.5), Math.Sqrt(0.5), -Math.Sqrt(2)]];
        foreach (var (points, others) in new[] { (analysis.Rows, analysis.Columns), (analysis.Columns, analysis.Rows) })
        {
            for (var k = 0; k < 2; k++)
            {
                Near(0, Enumerable.Range(0, 3).Sum(i => points.Standard[i, k] / 3));
                for (var i = 0; i < 3; i++)
                {
                    var exact = Math.Abs(standard[k][order[i]]);
                    Near(exact, Math.Abs(points.Standard[i, k]));
                    Near(exact * exact / 3, points.Contributions[i, k]);
                    Assert.Equal(exact * (k == 0 ? 1.0 / 3 : 1e-13), Math.Abs(points.Principal[i, k]), k == 0 ? 1e-14 : 1e-16);

                    // The table is symmetric, so a row and the column with the same number have the same profile.
                    Near(points.Principal[i, k], Enumerable.Range(0, 3).Sum(j => ordered[i * 3 + j] / (6.0 * M) * others.Standard[j, k]));
                }
            }

            // The last level differs from the average only along the second dimension.
            Near(0, points.SquaredCosines[Array.IndexOf(order, 2), 0]);
            Near(1, points.SquaredCosines[Array.IndexOf(order, 2), 1]);
        }
    }

    [Fact]
    public void LargeCountsKeepTheirDigits()
    {
        // For two by two counts, the singular value is (ad − bc) / √(product of the margins). Here ad − bc is 9 × 10¹⁷.
        const long Unit = 100_000_000_000_000_000;
        var near = Fit(CreateTable(2, 2, [Unit + 1, 2 * Unit - 1, 2 * Unit - 1, 4 * Unit + 1]));
        Assert.Equal(1, near.Rank);
        Assert.Equal(5e-18, near.SingularValues[0], 5e-26);

        // The largest possible total, with a perfect association.
        var largest = Fit(CreateTable(2, 2, [1L << 62, 0, 0, (1L << 62) - 1]));
        Near(1, largest.SingularValues[0]);
        Near(1, largest.TotalInertia);
    }

    [Fact]
    public void TheInertiaIsPearsonsStatisticDividedByTheTotal()
    {
        var table = CreateTable(3, 4, News);
        var fit = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [.. table.Axes.Select(axis => Generator.Of(axis))]);
        Near(fit.Pearson / 750, Fit(table).TotalInertia);
    }

    [Fact]
    public void AMapNeedsAnOrdinaryTwoWayTable()
    {
        var (injuries, a, b, _) = TableComparisonTests.Injuries();
        Refuse("A map needs two axes, and the table has 3.", injuries);
        Refuse("A map needs two axes, and the table has 1.", injuries.Project(a));
        Assert.Equal(1, Fit(injuries.Project(a, b)).Rank);

        TableAxis[] axes = [TableAxis.Create<int>("row", [0, 1]), TableAxis.Create<int>("column", [0, 1])];
        Refuse("Cell 2 is impossible", CountTable.Create(axes, [4, 3, 0, 5], CellMask.Create([true, true, false, true])));
        Refuse("Cell 2 is impossible", CountTable.Create(axes, [4, 3, 0, 0], CellMask.Create([true, true, false, false])),
            new MapOptions { OmitEmptyLevels = true });
        Refuse("The table has no counts", CountTable.Create(axes, [0, 0, 0, 0]), new MapOptions { OmitEmptyLevels = true });
        Assert.Throws<ArgumentNullException>("table", () => Fit(null!));
    }

    [Fact]
    public void AMapOverBudgetDoesNotAllocateTheMargins()
    {
        const int columns = 16_384;
        var table = CreateTable(2, columns, [.. Enumerable.Repeat(1L, 2 * columns)]);
        foreach (var omit in new[] { true, false })
        {
            var options = new MapOptions { OmitEmptyLevels = omit, MaxWorkspaceBytes = 1 };
            var bytes = AllocationCounter.Allocated(() => Assert.Throws<ArgumentException>("table", () => Fit(table, options)));
            Assert.True(bytes < sizeof(long) * columns);
        }
    }

    [Fact]
    public void AMapThatNeedsTooMuchMemoryIsRefused()
    {
        var table = Distinct.Table();
        var bytes = IndependenceResiduals.Estimate(3, 4, 3, 4, null);
        Refuse($"The map needs an estimated {bytes} bytes, and MaxWorkspaceBytes is {bytes - 1}.", table,
            new MapOptions { MaxWorkspaceBytes = bytes - 1 });
        var exact = new MapOptions { MaxWorkspaceBytes = bytes };
        Assert.Equal(2, Fit(table, exact).Rank);
        Assert.Equal(2, ResidualMap.Fit(table, exact, Token).Rank);

        // One dimension needs less, and an empty level needs little more than the table without it.
        var line = IndependenceResiduals.Estimate(3, 4, 3, 4, 1);
        Assert.True(line < bytes);
        Assert.Equal(1, Fit(table, new MapOptions { MaxDimensions = 1, MaxWorkspaceBytes = line }).Rows.Principal.ColumnCount);

        // The largest square table that the default limit on cells allows is within the default limit on memory.
        Assert.True(IndependenceResiduals.Estimate(1024, 1024, 1024, 1024, null) < MapOptions.DefaultMaxWorkspaceBytes);
        var counts = new long[1500 * 1500];
        for (var level = 0; level < 1500; level++)
            counts[level * 1501] = 1;
        var levels = Enumerable.Range(0, 1500).ToArray();
        Refuse("The map needs an estimated", CountTable.Create(
            [TableAxis.Create<int>("row", levels), TableAxis.Create<int>("column", levels)], counts, maxCells: counts.Length));
    }

    [Theory]
    [InlineData(40, 60, null)]
    [InlineData(300, 20, null)]
    [InlineData(20, 300, 1)]
    [InlineData(60, 60, 1)]
    public void AMapUsesNoMoreMemoryThanItsEstimate(int rows, int columns, int? most)
    {
        // The counts leave out the arrays that the decomposition rents, because the pool can use them again. With one
        // dimension, the other arrays of the decomposition are most of the memory.
        var options = new MapOptions { MaxDimensions = most };
        var table = CreateTable(rows, columns, [.. Enumerable.Range(0, rows * columns).Select(cell => 1L + cell * 7919L % 101)]);
        var bytes = IndependenceResiduals.Estimate(rows, columns, rows, columns, most);
        Assert.InRange(AllocationCounter.Allocated(() => Fit(table, options)), 1, bytes);
        Assert.InRange(AllocationCounter.Allocated(() => ResidualMap.Fit(table, options, Token)), 1, bytes);
    }

    [Fact]
    public void AnOptionOutsideItsRangeIsRefused()
    {
        var table = Distinct.Table();
        foreach (var bytes in new long[] { 0, -1 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(nameof(MapOptions.MaxWorkspaceBytes),
                () => Fit(table, new MapOptions { MaxWorkspaceBytes = bytes }));
        }

        foreach (var most in new[] { 0, -1 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(nameof(MapOptions.MaxDimensions),
                () => Fit(table, new MapOptions { MaxDimensions = most }));
        }

        foreach (var tolerance in new[] { 0, 1, -1e-9, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(nameof(MapOptions.RankTolerance),
                () => Fit(table, new MapOptions { RankTolerance = tolerance }));
        }

        // The second singular value is two thirds of the first.
        Assert.Equal(2, Fit(table, new MapOptions { RankTolerance = 0.66 }).Rank);
        var line = Fit(table, new MapOptions { RankTolerance = 0.67 });
        Assert.Equal((1, 1), (line.Rank, line.Rows.Principal.ColumnCount));
        Near(2.0 / 7, line.SingularValues[1]);
        Near(9.0 / 49, line.RetainedInertia);

        // Three rows have at most two dimensions, even if the tolerance is below the rounding of the third singular value.
        Assert.Equal(2, Fit(table, new MapOptions { RankTolerance = 1e-300 }).Rank);
    }

    [Fact]
    public void ACanceledRequestKeepsTheCallersToken()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var canceled = Assert.Throws<OperationCanceledException>(
            () => CorrespondenceAnalysis.Fit(Distinct.Table(), cancellationToken: source.Token));
        Assert.Equal(source.Token, canceled.CancellationToken);
    }

    private static CorrespondenceAnalysis Fit(CountTable table, MapOptions? options = null) =>
        CorrespondenceAnalysis.Fit(table, options, Token);

    // Both kinds of map read a table in the same way.
    private static void Refuse(string message, CountTable table, MapOptions? options = null)
    {
        foreach (var fit in new Action[] { () => Fit(table, options), () => ResidualMap.Fit(table, options, Token) })
            Assert.StartsWith(message, Assert.Throws<ArgumentException>(nameof(table), fit).Message, StringComparison.Ordinal);
    }
}
