// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableBasisTests
{
    [Fact]
    public void C29DependentInteractionKeepsItsRecipeAndEstimabilityTest()
    {
        var design = StructuralTable().Compile();
        var basis = new TableBasis(design, 2e-12, default);
        Assert.Equal(2e-12, basis.ColumnRank.Tolerance);
        Assert.Equal(12, basis.ColumnRank.Rank);
        Assert.Equal(9, Assert.Single(basis.ColumnRank.AliasedColumns).Index);
        Assert.Equal(-1, basis.CandidateToBasis[9]);
        Assert.Equal(13, basis.CandidateToBasis.Length);
        Assert.Equal(12, basis.BasisToCandidate.Length);
        var schema = basis.ColumnRank.Schema;
        Assert.False(basis.ColumnRank.IsEstimable(Contrast.ForColumn(schema.Columns[5])));
        Assert.False(basis.ColumnRank.IsEstimable(Contrast.ForColumn(schema.Columns[9])));
        var weights = new double[13];
        weights[5] = weights[9] = 1;
        Assert.True(basis.ColumnRank.IsEstimable(Contrast.Linear(schema, weights)));
        CheckColumns(basis);
    }

    [Fact]
    public void C11TheBasisRetainsAThreeWayProductInBothCodings()
    {
        var axes = Enumerable.Range(0, 3).Select(i => TableAxis.Create<int>($"x{i}", [0, 1])).ToArray();
        var table = CountTable.Create(axes, Enumerable.Repeat(1L, 8).ToArray());
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axes)), SamplingPlan.Poisson);
        foreach (var coding in new[] { CodingOptions.Sum, CodingOptions.Treatment })
        {
            var basis = new TableBasis(spec.Compile(coding), DesignRank.DefaultTolerance, default);
            Assert.Same(basis.ColumnRank.Schema, basis.Matrix.Schema);
            Assert.Equal(8, basis.ColumnRank.Rank);
            Assert.Equal(3, basis.Design.Columns[basis.BasisToCandidate[7]].Term.Axes.Count);
            CheckColumns(basis);
        }
    }

    [Fact]
    public void LargeWeightsDoNotSetAnInfiniteRoundingAllowance()
    {
        var basis = new TableBasis(StructuralTable().Compile(), DesignRank.DefaultTolerance, default);
        const double Small = 4e12 * double.Epsilon;
        var contrast = basis.CreateContrast([0, 1], [double.MaxValue, -double.MaxValue / 2, 0, double.Epsilon,
            Small, double.Epsilon - Small]);

        // Both cells have intercept one. Their weights can have a finite sum even if their magnitudes do not.
        Assert.Equal(double.MaxValue / 2, contrast.RowSpan(0)[0]);
        Assert.Equal(double.Epsilon, contrast.RowSpan(1)[0]);
        // The same residual of one unit counts as rounding when the two terms are trillions of units.
        Assert.Equal(0, contrast.RowSpan(2)[0]);
    }

    [Fact]
    public void BudgetChargesTheOriginalWidthAndSimultaneousSolverArrays()
    {
        const long limit = 256L * 1024 * 1024;
        Assert.Equal(limit, LogLinearOptions.DefaultMaxWorkspaceBytes);
        // The retained matrix, the three solver matrices and the rotation alone exceed the cap.
        const long minimum = 8L * (4 * 65536 * 128 + 128 * 128);
        Assert.Equal(268566528L, minimum);
        Assert.True(TableWorkspace.Estimate(65536, 65536, 128, 2) > minimum);
        Assert.Equal(268429504L, TableWorkspace.Estimate(21068, 21068, 128, 2));
        Assert.True(TableWorkspace.Estimate(21069, 21069, 128, 2) > limit);
        // At most eight columns can survive. Both the full design and the rank work still scale with c.
        Assert.True(TableWorkspace.Estimate(128, 8, 128, 2) - TableWorkspace.Estimate(128, 8, 8, 2)
            >= 8L * 8 * (128 - 8));
        Assert.Null(TableWorkspace.Estimate(65536, 65536, 65536, 1));
        Assert.NotNull(TableWorkspace.Estimate(46340, 46340, 46340, 2));
        Assert.Null(TableWorkspace.Estimate(46341, 46341, 46341, 2));
    }

    internal static LogLinearSpec StructuralTable()
    {
        var s = TableAxis.Create<int>("S", [0, 1]);
        var a = TableAxis.Create<int>("A", [0, 1]);
        var h = TableAxis.Create<int>("H", [0, 1, 2, 3]);
        var support = Enumerable.Range(0, 16).Select(i => i != 3 && i != 7).ToArray();
        var table = CountTable.Create([s, a, h], support.Select(x => x ? 5L : 0L).ToArray(), CellMask.Create(support));
        var terms = GeneratorSet.Maximal(Generator.Of(s, a), Generator.Of(s, h), Generator.Of(a, h));
        return LogLinearSpec.Create(table, terms, SamplingPlan.Poisson);
    }

    private static void CheckColumns(TableBasis basis)
    {
        var matrix = basis.Matrix;
        for (var j = 0; j < matrix.ColumnCount; j++)
        {
            var original = basis.BasisToCandidate[j];
            Assert.Equal(j, basis.CandidateToBasis[original]);
            for (var i = 0; i < matrix.RowCount; i++)
                Assert.Equal(basis.Design.EvaluateCell(basis.Design.RowToCell[i], original), matrix[i, j]);
        }
    }
}
