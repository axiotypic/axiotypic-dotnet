// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Categorical.Tests.CompleteIndicatorTests;
using static Axiotypic.Statistics.Categorical.Tests.ExactMap;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;
using static Axiotypic.Statistics.Categorical.Tests.TableReference;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class MultipleCorrespondenceAnalysisTests
{
    private static readonly long[] Cube = [9, 2, 4, 1, 3, 5, 2, 6, 1, 4, 7, 2, 3, 3, 1, 8, 2, 5, 6, 1, 2, 4, 3, 7];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C50SevenCategoriesOfTwoFactorsHaveAnInertiaOfTwoAndAHalf()
    {
        // The squared singular values of the two-way table are 19/80 and 1/9. Each value s gives inertias of (1 ± s)/2 here,
        // and the extra level of the second factor gives 1/2.
        var s = Math.Sqrt(19.0 / 80);
        double[] expected = [(1 + s) / 2, 2.0 / 3, 0.5, 1.0 / 3, (1 - s) / 2];
        foreach (var indicator in new[] { Expand(Pairs), CompleteIndicator.FromTable(Pairs) })
        {
            var analysis = Fit(indicator);
            Assert.Equal((5, 5, 2.5), (analysis.Rank, analysis.SingularValues.Length, analysis.TotalInertia));
            for (var k = 0; k < 5; k++)
                Near(expected[k], Square(analysis.SingularValues[k]));
            Near(2.5, analysis.RetainedInertia);
            Assert.Equal((indicator.RowCount, 7), (analysis.Rows.Principal.RowCount, analysis.Categories.Principal.RowCount));
            CheckGeometry(analysis);
        }
    }

    [Theory]
    [MemberData(nameof(CorrespondenceAnalysisTests.Tables), MemberType = typeof(CorrespondenceAnalysisTests))]
    public void C50TwoFactorsGiveThePointsOfTheirTwoWayTable(string name)
    {
        var exact = CorrespondenceAnalysisTests.Find(name);
        var (rows, columns) = (exact.RowCount, exact.ColumnCount);
        var analysis = Fit(CompleteIndicator.FromTable(exact.Table()));
        var inertias = exact.SingularValues.SelectMany(value => new[] { (1 + value) / 2, (1 - value) / 2 }).ToList();
        inertias.AddRange(Enumerable.Repeat(0.5, rows + columns - 2 - inertias.Count));
        inertias.Sort((first, second) => second.CompareTo(first));
        Assert.Equal((inertias.Count, (rows + columns - 2) / 2.0), (analysis.Rank, analysis.TotalInertia));
        for (var k = 0; k < inertias.Count; k++)
            Near(inertias[k], Square(analysis.SingularValues[k]));

        // Both dimensions of a singular value have its points. In the second one, the two factors are on opposite sides.
        var points = analysis.Categories.Standard;
        foreach (var (value, group) in exact.Groups())
        {
            foreach (var side in new[] { 1, -1 })
            {
                var kept = Enumerable.Range(0, inertias.Count).Where(k => Math.Abs(inertias[k] - (1 + side * value) / 2) < 1e-9).ToArray();
                Assert.Equal(group.Length, kept.Length);
                for (var first = 0; first < rows + columns; first++)
                {
                    for (var second = 0; second < rows + columns; second++)
                    {
                        var sign = first < rows == second < rows ? 1 : side;
                        Near(sign * group.Sum(k => Point(first, k) * Point(second, k)),
                            kept.Sum(k => points[first, k] * points[second, k]));
                    }
                }
            }
        }

        double Point(int category, int k) => category < rows ? Standard(exact.RowVectors, category, k)
            : Standard(exact.ColumnVectors, category - rows, k);
    }

    [Fact]
    public void PointsSolveTheEquationsOfTheTwoWayTables()
    {
        foreach (var levels in new int[][] { [2, 3, 4], [2, 2, 3, 2], [4, 6] })
        {
            var analysis = Fit(CompleteIndicator.FromTable(CountTable.Create(Axes(levels), Cube)));
            Assert.Equal(levels.Sum() - levels.Length, analysis.Rank);
            Assert.Equal((double)analysis.Rank / levels.Length, analysis.TotalInertia);
            CheckGeometry(analysis);
        }
    }

    [Fact]
    public void C50TheMapDependsOnlyOnTheTwoWayTables()
    {
        // The first data have the four combinations of three answers with an even number of yes, and the second those with an
        // odd number. In each, two answers always decide the third. The last have all eight.
        long[][] counts = [[2, 0, 0, 2, 0, 2, 2, 0], [0, 2, 2, 0, 2, 0, 0, 2], [1, 1, 1, 1, 1, 1, 1, 1]];
        Compare(counts);
        foreach (var table in counts)
        {
            // No two answers are related, so every dimension has an inertia of 1/3.
            Assert.All(Fit(CompleteIndicator.FromTable(CountTable.Create(Axes(2, 2, 2), table))).SingularValues.ToArray(),
                value => Near(1.0 / 3, value * value));
        }

        // The same change to a table with related answers. Its third-order association differs, and its map does not.
        Compare([[6, 2, 3, 4, 2, 3, 4, 9], [7, 1, 2, 5, 1, 4, 5, 8]]);

        static void Compare(long[][] tables)
        {
            var all = Array.ConvertAll(tables, table => CompleteIndicator.FromTable(CountTable.Create(Axes(2, 2, 2), table)));
            var first = Fit(all[0]);
            foreach (var other in all.Skip(1))
            {
                Assert.NotEqual(tables[0], tables[Array.IndexOf(all, other)]);
                var second = Fit(other);
                var (products, others) = (all[0].CrossProducts(), other.CrossProducts());
                for (var j = 0; j < 6; j++)
                {
                    Near(first.Categories.SquaredDistances[j], second.Categories.SquaredDistances[j]);
                    for (var k = 0; k < 6; k++)
                    {
                        Assert.Equal(products[j, k], others[j, k]);
                        Near(Product(first.Categories.Principal, j, k), Product(second.Categories.Principal, j, k));
                        Near(Product(first.Categories.Standard, j, k), Product(second.Categories.Standard, j, k));
                    }
                }

                for (var k = 0; k < 3; k++)
                    Near(first.SingularValues[k], second.SingularValues[k]);
            }
        }
    }

    [Fact]
    public void RepeatedRowsHaveOnePoint()
    {
        var table = CountTable.Create(Axes(2, 3, 4), Cube);
        var expanded = Fit(Expand(table));
        var merged = Expand(table).Merge();
        var compressed = Fit(merged);
        Assert.Equal((91, 24), (expanded.Indicator.RowCount, merged.RowCount));
        Assert.Equal((6, 6), (expanded.Rank, compressed.Rank));
        for (var k = 0; k < 6; k++)
        {
            Near(expanded.SingularValues[k], compressed.SingularValues[k]);
            // The signs of a dimension are arbitrary, so take them from its largest point.
            var top = Enumerable.Range(0, 9).MaxBy(j => Math.Abs(expanded.Categories.Principal[j, k]));
            var sign = Math.Sign(expanded.Categories.Principal[top, k]) * Math.Sign(compressed.Categories.Principal[top, k]);
            for (var j = 0; j < 9; j++)
            {
                Near(expanded.Categories.Principal[j, k], sign * compressed.Categories.Principal[j, k]);
                Near(expanded.Categories.Contributions[j, k], compressed.Categories.Contributions[j, k]);
                Near(expanded.Categories.SquaredCosines[j, k], compressed.Categories.SquaredCosines[j, k]);
            }

            for (var i = 0; i < 91; i++)
            {
                var row = merged.RowByInput[i];
                Near(expanded.Rows.Principal[i, k], sign * compressed.Rows.Principal[row, k]);
                Near(expanded.Rows.Contributions[i, k] * merged.Frequencies[row], compressed.Rows.Contributions[row, k]);
                Near(expanded.Rows.Masses[i] * merged.Frequencies[row], compressed.Rows.Masses[row]);
            }
        }

        // Only the proportions matter, even for counts that a double cannot hold.
        const long large = 20_000_000_000_000_003;
        var scaled = Fit(CompleteIndicator.FromTable(CountTable.Create([.. table.Axes], Array.ConvertAll(Cube, count => count * large))));
        for (var k = 0; k < 6; k++)
            Near(compressed.SingularValues[k], scaled.SingularValues[k]);
    }

    [Fact]
    public void FactorsWithTheSameAnswersShareTheirPoints()
    {
        // B always has the level of A. Half of the possible dimensions then have no inertia, and the others have it all.
        var axes = Axes(3, 3);
        var analysis = Fit(CompleteIndicator.FromRows(axes, [0, 0, 1, 1, 2, 2, 0, 0, 1, 1, 0, 0]));
        Assert.Equal((2, 4, 2), (analysis.Rank, analysis.SingularValues.Length, analysis.TotalInertia));
        for (var k = 0; k < 4; k++)
            Near(k < 2 ? 1 : 0, analysis.SingularValues[k]);
        CheckGeometry(analysis);
        for (var level = 0; level < 3; level++)
        {
            for (var k = 0; k < 2; k++)
                Near(analysis.Categories.Principal[level, k], analysis.Categories.Principal[level + 3, k]);
        }

        // Two rows have one dimension, however many categories there are.
        var pair = Fit(CompleteIndicator.FromRows(Axes(2, 2, 2), [0, 0, 1, 1, 1, 1]), new MapOptions { OmitEmptyLevels = true });
        Assert.Equal((1, 1, 2.0 / 3), (pair.Rank, pair.SingularValues.Length, pair.TotalInertia));
        Near(2.0 / 3, pair.RetainedInertia);
        CheckGeometry(pair);
    }

    [Fact]
    public void ALevelWithoutObservationsIsRefusedOrKeepsItsPlace()
    {
        // The table of the first test with an empty level at the start of A and in the middle of B.
        long[] counts = [0, 0, 0, 0, 0, 2, 1, 0, 2, 1, 1, 3, 0, 0, 2, 0, 1, 0, 2, 1];
        var indicator = CompleteIndicator.FromTable(CountTable.Create(Axes(4, 5), counts));
        var error = Assert.Throws<ArgumentException>("indicator", () => Fit(indicator));
        Assert.StartsWith("No observation has level 0 of axis 0.", error.Message, StringComparison.Ordinal);

        var analysis = Fit(indicator, new MapOptions { OmitEmptyLevels = true });
        var small = Fit(CompleteIndicator.FromTable(Pairs));
        Assert.Equal((5, 2.5, 9), (analysis.Rank, analysis.TotalInertia, analysis.Categories.Principal.RowCount));
        int[] source = [-1, 0, 1, 2, 3, 4, -1, 5, 6];
        for (var j = 0; j < 9; j++)
        {
            Assert.Equal(source[j] < 0, double.IsNaN(analysis.Categories.SquaredDistances[j]));
            for (var k = 0; k < 5; k++)
            {
                if (source[j] < 0)
                {
                    Assert.Equal((double.NaN, double.NaN, 0), (analysis.Categories.Standard[j, k], analysis.Categories.Principal[j, k],
                        analysis.Categories.Contributions[j, k]));
                }
                else
                {
                    Near(Math.Abs(small.Categories.Principal[source[j], k]), Math.Abs(analysis.Categories.Principal[j, k]));
                    Near(small.Categories.Contributions[source[j], k], analysis.Categories.Contributions[j, k]);
                }
            }
        }
    }

    [Fact]
    public void AFactorWithOneAnswerIsAtTheCenter()
    {
        // Every row has the only observed level of C, so it adds a factor and no dimension.
        var indicator = CompleteIndicator.FromTable(CountTable.Create(Axes(3, 4, 1), Pairs.Counts.ToArray()));
        var analysis = Fit(indicator);
        Assert.Equal((5, 5.0 / 3), (analysis.Rank, analysis.TotalInertia));
        Assert.Equal(0, analysis.Categories.SquaredDistances[7]);
        for (var k = 0; k < 5; k++)
        {
            Assert.Equal((0, 0), (analysis.Categories.Principal[7, k], analysis.Categories.Contributions[7, k]));
            Assert.Equal(double.NaN, analysis.Categories.SquaredCosines[7, k]);
        }

        CheckGeometry(analysis);
        // With one answer for each factor, all rows are the same.
        var none = Fit(CompleteIndicator.FromRows(Axes(1, 1), [0, 0, 0, 0]));
        Assert.Equal((0, 0, 0, 0), (none.Rank, none.SingularValues.Length, none.TotalInertia, none.RetainedInertia));
        Assert.Equal((2, 0), (none.Rows.Principal.RowCount, none.Rows.Principal.ColumnCount));
    }

    [Fact]
    public void AMissingLevelCanHaveAPoint()
    {
        var indicator = CompleteIndicator.FromRows(Axes(2, 2, 3), [0, 1, 2, 1, -1, 0, 1, 0, 1, 0, -1, 1, 0, 0, 0, 1, 1, 2, 0, 1, 0],
            missing: MissingLevelHandling.AddCategory);
        var analysis = Fit(indicator);
        Assert.Equal((5, 5.0 / 3, 8), (analysis.Rank, analysis.TotalInertia, analysis.Categories.Principal.RowCount));
        Assert.Equal(7.0 / 2 - 1, analysis.Categories.SquaredDistances[indicator.GetColumn(1, -1)], 1e-10);
        CheckGeometry(analysis);
    }

    [Fact]
    public void FewerDimensionsKeepTheFirstOnes()
    {
        var indicator = CompleteIndicator.FromTable(Pairs);
        var full = Fit(indicator);
        var part = Fit(indicator, new MapOptions { MaxDimensions = 2 });
        Assert.Equal((5, 5, 2.5), (part.Rank, part.SingularValues.Length, part.TotalInertia));
        Near((1 + Math.Sqrt(19.0 / 80)) / 2 + 2.0 / 3, part.RetainedInertia);
        Assert.Equal((2, 2), (part.Rows.Principal.ColumnCount, part.Categories.Principal.ColumnCount));
        Assert.Equal(full.Categories.SquaredDistances.ToArray(), part.Categories.SquaredDistances.ToArray());
        for (var j = 0; j < 7; j++)
            Near(full.Categories.Principal[j, 1], part.Categories.Principal[j, 1]);
        Assert.Same(indicator, part.Indicator);
        Assert.Equal(2, part.Options.MaxDimensions);
    }

    [Fact]
    public void InvalidRequestsAreRefused()
    {
        var indicator = CompleteIndicator.FromTable(Pairs);
        Assert.Throws<ArgumentNullException>("indicator", () => Fit(null!));
        Assert.Throws<ArgumentException>("indicator", () => Fit(CompleteIndicator.FromRows(Axes(2), [0, 1])));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fit(indicator, new MapOptions { MaxDimensions = 0 }));
        Assert.Throws<OverflowException>(() => Fit(CompleteIndicator.FromRows(Axes(2, 2), [0, 0, 1, 1], [long.MaxValue / 2, 1])));
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => MultipleCorrespondenceAnalysis.Fit(indicator, cancellationToken: source.Token));

        // Ten rows and seven columns in two blocks.
        var bytes = IndependenceResiduals.Estimate(10, 7, 10, 7, null, 2);
        Assert.Equal(5, Fit(indicator, new MapOptions { MaxWorkspaceBytes = bytes }).Rank);
        Assert.Throws<ArgumentException>("indicator", () => Fit(indicator, new MapOptions { MaxWorkspaceBytes = bytes - 1 }));
        Assert.Equal(long.MaxValue, IndependenceResiduals.Estimate(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, null));
    }

    [Fact]
    public void AMapUsesNoMoreMemoryThanItsEstimate()
    {
        var table = CountTable.Create(Axes(6, 8, 5), [.. Enumerable.Range(0, 240).Select(cell => 1L + cell * 7919L % 101)]);
        var indicator = CompleteIndicator.FromTable(table);
        Assert.InRange(AllocationCounter.Allocated(() => Fit(indicator)), 1, IndependenceResiduals.Estimate(240, 19, 240, 19, null, 3));
    }

    // Checks every number of a map that keeps all dimensions with inertia, from whole-number counts.
    private static void CheckGeometry(MultipleCorrespondenceAnalysis analysis)
    {
        var indicator = analysis.Indicator;
        var (factors, total) = (indicator.Axes.Count, (double)indicator.Total);
        var (products, columnTotals) = (indicator.CrossProducts(), indicator.ColumnTotals.ToArray());
        var (rows, categories) = (analysis.Rows, analysis.Categories);
        var present = Enumerable.Range(0, indicator.ColumnCount).Where(j => columnTotals[j] > 0).ToArray();
        // No inertia is missing, so no dimension is.
        Near(analysis.TotalInertia, analysis.SingularValues.ToArray().Sum(Square));
        Near((double)(present.Length - factors) / factors, analysis.RetainedInertia);
        for (var k = 0; k < analysis.Rank; k++)
        {
            var inertia = Square(analysis.SingularValues[k]);
            Near(1, present.Sum(j => columnTotals[j] * Square(categories.Standard[j, k])) / (factors * total));
            Near(1, present.Sum(j => categories.Contributions[j, k]));
            for (var axis = 0; axis < factors; axis++)
            {
                // The average point of each factor is the center.
                Near(0, present.Where(j => indicator.AxisByColumn[j] == axis).Sum(j => columnTotals[j] * categories.Standard[j, k]) / total);
            }

            foreach (var j in present)
            {
                // The two-way tables take the points of a dimension to themselves, times its inertia.
                Near(inertia * categories.Standard[j, k],
                    present.Sum(other => products[j, other] * categories.Standard[other, k]) / (factors * (double)columnTotals[j]));
                Near(analysis.SingularValues[k] * categories.Standard[j, k], categories.Principal[j, k]);
                Near(columnTotals[j] * Square(categories.Standard[j, k]) / (factors * total), categories.Contributions[j, k]);
                // A category is at the average of the rows that have it.
                Near(Enumerable.Range(0, indicator.RowCount).Where(i => indicator.Columns(i)[indicator.AxisByColumn[j]] == j)
                    .Sum(i => indicator.Frequencies[i] * rows.Standard[i, k]) / columnTotals[j], categories.Principal[j, k]);
            }

            for (var i = 0; i < indicator.RowCount; i++)
                Near(indicator.Columns(i).ToArray().Average(j => categories.Standard[j, k]), rows.Principal[i, k]);
        }

        foreach (var j in present)
        {
            Near(columnTotals[j] / (factors * total), categories.Masses[j]);
            Near(total / columnTotals[j] - 1, categories.SquaredDistances[j]);
            foreach (var other in present)
            {
                Near(total * (1.0 / columnTotals[j] + 1.0 / columnTotals[other]
                    - 2.0 * products[j, other] / ((double)columnTotals[j] * columnTotals[other])), Distance(categories.Principal, j, other));
            }
        }

        for (var i = 0; i < indicator.RowCount; i++)
        {
            Near(indicator.Frequencies[i] / total, rows.Masses[i]);
            for (var other = 0; other < indicator.RowCount; other++)
            {
                // Each profile has 1/Q in its columns, and the share of a column with n observations is n/(QN).
                Near(Enumerable.Range(0, factors).Where(axis => indicator.Columns(i)[axis] != indicator.Columns(other)[axis])
                    .Sum(axis => total / columnTotals[indicator.Columns(i)[axis]] + total / columnTotals[indicator.Columns(other)[axis]])
                    / factors, Distance(rows.Principal, i, other));
            }
        }
    }

    private static double Product(ReadOnlyNumericMatrix<double> points, int first, int second) =>
        Enumerable.Range(0, points.ColumnCount).Sum(k => points[first, k] * points[second, k]);

    private static double Distance(ReadOnlyNumericMatrix<double> points, int first, int second) =>
        Enumerable.Range(0, points.ColumnCount).Sum(k => Square(points[first, k] - points[second, k]));

    private static MultipleCorrespondenceAnalysis Fit(CompleteIndicator indicator, MapOptions? options = null) =>
        MultipleCorrespondenceAnalysis.Fit(indicator, options, Token);
}
