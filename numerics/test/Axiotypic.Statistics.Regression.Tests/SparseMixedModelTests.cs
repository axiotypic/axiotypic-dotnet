// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GeneralizedLinearMixedModel;

namespace Axiotypic.Statistics.Regression;

public sealed partial class MixedModelTests
{
    [Theory]
    [InlineData(Family.Gaussian, MixedModelMethod.RestrictedMaximumLikelihood, Covariance.Unstructured)]
    [InlineData(Family.Gaussian, MixedModelMethod.MaximumLikelihood, Covariance.Diagonal)]
    [InlineData(Family.Binomial, MixedModelMethod.Laplace, Covariance.Unstructured)]
    [InlineData(Family.Poisson, MixedModelMethod.Laplace, Covariance.Unstructured)]
    public void SparseSlopesAgreeWithDenseFits(Family family, MixedModelMethod method, Covariance covariance)
    {
        var spec = Schools(family, covariance);
        var dense = Fit(spec, method, factorization: MixedModelFactorization.Dense).GetFitOrThrow();
        var sparse = Fit(spec, method, factorization: MixedModelFactorization.Sparse).GetFitOrThrow();
        CompareFactors(dense, sparse);
        if (family == Family.Gaussian)
        {
            Assert.Equal(dense.GetCoefficientTest(1).DegreesOfFreedom, sparse.GetCoefficientTest(1).DegreesOfFreedom, 4);
            if (method == MixedModelMethod.RestrictedMaximumLikelihood)
            {
                Assert.Equal(dense.KenwardRoger.Covariance[1, 1], sparse.KenwardRoger.Covariance[1, 1], 7);
            }
        }
    }

    [Fact]
    public void SparseCrossedBlocksRecoverTheOriginalGroupOrder()
    {
        // A cycle needs fill. Unbalanced degrees permute the coordinates and the
        // unused key must remain in the reported modes with zero contribution.
        var rows = Enumerable.Range(0, 144).ToArray();
        var school = rows.Select(i => i / 12).ToArray();
        var reader = rows.Select(i => (school[i] + i % 3) % 12).ToArray();
        reader[0] = 5;
        var readers = GroupIndex.Create(Series.Create(reader, name: "reader"), Enumerable.Range(0, 13).Reverse().ToArray());
        var design = new DesignMatrixBuilder(rows.Length).Intercept().Build();
        var y = rows.Select(i => 4.0 + Math.Sin(school[i] * 1.2) + 0.7 * Math.Cos(reader[i] * 2.1)
            + 0.2 * Math.Cos(0.9 * i)).ToArray();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(Groups(school), design).WithVarying(readers, design);
        var dense = Fit(spec, factorization: MixedModelFactorization.Dense).GetFitOrThrow();
        var sparse = Fit(spec, factorization: MixedModelFactorization.Sparse).GetFitOrThrow();
        CompareFactors(dense, sparse);
        Assert.Equal(0, sparse.Varying[1].Modes[0, 0]);
        Assert.Equal(dense.KenwardRoger.GetCoefficientTest(0).DegreesOfFreedom,
            sparse.KenwardRoger.GetCoefficientTest(0).DegreesOfFreedom, 5);
    }

    [Theory]
    [InlineData(3, MixedModelFactorization.Sparse)]
    [InlineData(2, MixedModelFactorization.Dense)]
    public void AutomaticIsSparseWhenGroupCoordinatesOutnumberPopulationCoefficients(int count, MixedModelFactorization expected)
    {
        var rows = Enumerable.Range(0, 4 * count).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", rows.Select(i => i % 4 - 1.5).ToArray()).Build();
        var y = rows.Select(i => 3.0 * (i / 4) + (i % 4) + Math.Sin(i)).ToArray();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(Groups(rows.Select(i => i / 4).ToArray()), new DesignMatrixBuilder(rows.Length).Intercept().Build());
        var fit = Fit(spec).GetFitOrThrow();
        Success(fit);
        Assert.Equal(expected, fit.Factorization);
    }

    [Fact]
    public void SparseAutomaticSelectionScalesToThousandsOfGroups()
    {
        const int count = 4096;
        var rows = Enumerable.Range(0, 3 * count).ToArray();
        var design = new DesignMatrixBuilder(rows.Length).Intercept().Build();
        var y = rows.Select(i => 4.0 + (i / 3 % 2 == 0 ? 2 : -2) + (i % 3 - 1)).ToArray();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(Groups(rows.Select(i => i / 3).ToArray()), design);
        var fit = Fit(spec).GetFitOrThrow();
        Success(fit);
        Assert.Equal(MixedModelFactorization.Sparse, fit.Factorization);
        Assert.Equal(4, fit.Coefficients[0], 8);
        Assert.Equal(1, fit.Dispersion, 6);
        Assert.Equal(4.0 * count / (count - 1) - 1.0 / 3, fit.Varying[0].Covariance[0, 0], 6);
        Assert.Equal(4.0 / (count - 1), fit.Covariance[0, 0], 9);
    }

    [Fact]
    public void SparseRemlConvergesWhenGroupVarianceDominatesTheResidual()
    {
        // The population intercept pivot loses nearly all its initial value during elimination.
        const int count = 500;
        var random = new Philox(4);
        var keys = Enumerable.Range(0, count).SelectMany(g => Enumerable.Repeat(g, 2 + random.NextInt32(5))).ToArray();
        var effects = Enumerable.Range(0, count).Select(_ => 50 * (random.NextDouble() - 0.5)).ToArray();
        var x = keys.Select(_ => random.NextDouble() - 0.5).ToArray();
        var y = keys.Select((g, i) => effects[g] + 2 * x[i] + random.NextDouble() - 0.5).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
        var local = new DesignMatrixBuilder(keys.Length).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity).WithVarying(Groups(keys), local);

        var fit = Fit(spec).GetFitOrThrow();
        Success(fit);
        Assert.Equal(MixedModelFactorization.Sparse, fit.Factorization);
        // Dense REML on the same synthetic observations.
        Assert.Equal(-2652.4439430570246, fit.LogLikelihood, 7);
        Assert.Equal(2.048570787630767, fit.Coefficients[1], 7);
    }

    [Fact]
    public void SparseBoundaryAndInvalidStrategy()
    {
        var design = new DesignMatrixBuilder(9).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 3, 2, 3, 1, 3, 2, 1]), Link.Identity)
            .WithVarying(Groups([1, 1, 1, 2, 2, 2, 3, 3, 3]), design);
        var fit = Fit(spec, factorization: MixedModelFactorization.Sparse).GetFitOrThrow();
        CompareFactors(Fit(spec, factorization: MixedModelFactorization.Dense).GetFitOrThrow(), fit);
        Assert.True(fit.IsSingular);
        Assert.Throws<ArgumentOutOfRangeException>(() => Fit(spec, factorization: (MixedModelFactorization)100).GetFitOrThrow());
    }

    private static void CompareFactors(MixedModelFit dense, MixedModelFit sparse)
    {
        Success(dense);
        Success(sparse);
        Assert.Equal(MixedModelFactorization.Dense, dense.Factorization);
        Assert.Equal(MixedModelFactorization.Sparse, sparse.Factorization);
        Assert.Equal(dense.LogLikelihood, sparse.LogLikelihood, 8);
        Assert.Equal(dense.Dispersion, sparse.Dispersion, 6);
        Assert.Equal(dense.IsSingular, sparse.IsSingular);
        for (var i = 0; i < dense.Rank; i++)
        {
            Assert.Equal(dense.Coefficients[i], sparse.Coefficients[i], 6);
            for (var j = 0; j < dense.Rank; j++)
            {
                Assert.Equal(dense.Covariance[i, j], sparse.Covariance[i, j], 6);
            }
        }

        for (var i = 0; i < dense.ObservationCount; i++)
        {
            Assert.InRange(Math.Abs(dense.FittedValues[i] - sparse.FittedValues[i]), 0, 2e-6);
        }

        for (var i = 0; i < dense.Varying.Count; i++)
        {
            var block = dense.Varying[i].Block;
            for (var j = 0; j < block.Design.ColumnCount; j++)
            {
                for (var g = 0; g < block.Groups.Count; g++)
                {
                    Assert.InRange(Math.Abs(dense.Varying[i].Modes[g, j] - sparse.Varying[i].Modes[g, j]), 0, 2e-6);
                    Assert.InRange(Math.Abs(dense.Varying[i].ModeErrors[g, j] - sparse.Varying[i].ModeErrors[g, j]), 0, 2e-6);
                }
            }
        }
    }
}
