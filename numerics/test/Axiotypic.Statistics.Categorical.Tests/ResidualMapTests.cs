// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.ExactMap;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class ResidualMapTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Tables => CorrespondenceAnalysisTests.Tables;

    [Theory]
    [MemberData(nameof(Tables))]
    public void C49EachProductOfPointsIsAResidual(string name)
    {
        var exact = CorrespondenceAnalysisTests.Find(name);
        var map = ResidualMap.Fit(exact.Table(), cancellationToken: Token);
        var rank = exact.SingularValues.Length;
        var scale = Math.Sqrt(exact.Total);
        Assert.Equal(rank, map.Rank);
        Assert.Equal((exact.RowCount, rank), (map.Rows.RowCount, map.Rows.ColumnCount));
        Assert.Equal((exact.ColumnCount, rank), (map.Columns.RowCount, map.Columns.ColumnCount));
        Near(exact.Total * exact.Inertia, map.Pearson);
        Near(exact.Total * exact.Inertia, map.RetainedPearson);
        for (var row = 0; row < exact.RowCount; row++)
        {
            for (var column = 0; column < exact.ColumnCount; column++)
            {
                var cell = row * exact.ColumnCount + column;
                var expected = exact.Total * Mass(exact.RowVectors, row) * Mass(exact.ColumnVectors, column);
                var residual = (exact.Counts[cell] - expected) / Math.Sqrt(expected);
                Near(residual, map.Residuals[cell]);
                Near(residual, Product(map, row, column));
            }
        }

        // Each side has the same share of a singular value, so neither set of points is stretched.
        for (var k = 0; k < rank; k++)
        {
            Near(exact.SingularValues[k] * scale, map.SingularValues[k]);
            Near(exact.SingularValues[k] * scale, Enumerable.Range(0, exact.RowCount).Sum(i => Square(map.Rows[i, k])));
            Near(exact.SingularValues[k] * scale, Enumerable.Range(0, exact.ColumnCount).Sum(j => Square(map.Columns[j, k])));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheErrorIsTheOmittedPartOfPearsonsStatistic(int most)
    {
        // The second and third singular values are equal, so a map with two dimensions is not unique. Its error is.
        var exact = TiedPair;
        var map = ResidualMap.Fit(exact.Table(), new MapOptions { MaxDimensions = most }, Token);
        Assert.Equal((3, most), (map.Rank, map.Rows.ColumnCount));
        Assert.Equal(3, map.SingularValues.Length);
        var omitted = exact.Total * exact.SingularValues.Skip(most).Sum(Square);
        var error = Enumerable.Range(0, 16).Sum(cell => Square(map.Residuals[cell] - Product(map, cell / 4, cell % 4)));
        Near(omitted, error);
        Near(exact.Total * exact.Inertia, map.Pearson);
        Near(omitted, map.Pearson - map.RetainedPearson);
    }

    [Fact]
    public void TheResidualsAreThoseOfTheModelOfIndependence()
    {
        var table = TiedPair.Table();
        var fit = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [.. table.Axes.Select(axis => Generator.Of(axis))]);
        var map = ResidualMap.Fit(table, cancellationToken: Token);
        Near(fit.Pearson, map.Pearson);
        for (var cell = 0; cell < 16; cell++)
            Near(fit.PearsonResiduals[cell], map.Residuals[cell]);
    }

    [Fact]
    public void AnEmptyLevelKeepsItsPlace()
    {
        long[] counts = [35, 0, 32, 60, 48, 0, 0, 0, 0, 0, 8, 0, 68, 192, 432, 20, 0, 152, 0, 528];
        var options = new MapOptions { OmitEmptyLevels = true };
        var map = ResidualMap.Fit(CreateTable(4, 5, counts), options, Token);
        var dense = ResidualMap.Fit(Distinct.Table(), cancellationToken: Token);
        Assert.Same(options, map.Options);
        Near(dense.Pearson, map.Pearson);
        int[] rows = [0, -1, 1, 2], columns = [0, -1, 1, 2, 3];
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 5; column++)
            {
                var empty = rows[row] < 0 || columns[column] < 0;
                var expected = empty ? double.NaN : dense.Residuals[rows[row] * 4 + columns[column]];
                Assert.Equal(expected, map.Residuals[row * 5 + column]);
                if (empty)
                    Assert.Equal(double.NaN, Product(map, row, column));
                else
                    Near(expected, Product(map, row, column));
            }
        }
    }

    [Fact]
    public void ResidualsOfZeroGiveNoDimensions()
    {
        var map = ResidualMap.Fit(CreateTable(2, 3, [2, 4, 6, 3, 6, 9]), cancellationToken: Token);
        Assert.Equal((0, 0, 0), (map.Rank, map.Pearson, map.RetainedPearson));
        Assert.Equal([0, 0, 0, 0, 0, 0], map.Residuals);
        Assert.Equal((2, 0, 3, 0), (map.Rows.RowCount, map.Rows.ColumnCount, map.Columns.RowCount, map.Columns.ColumnCount));
    }

    private static double Product(ResidualMap map, int row, int column)
    {
        var sum = double.IsNaN(map.Rows[row, 0]) || double.IsNaN(map.Columns[column, 0]) ? double.NaN : 0;
        for (var k = 0; k < map.Rows.ColumnCount; k++)
            sum += map.Rows[row, k] * map.Columns[column, k];
        return sum;
    }
}
