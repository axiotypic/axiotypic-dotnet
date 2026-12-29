// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class VaryingTests
{
    [Fact]
    public void FixedEffectSolversCannotSilentlyDropVaryingTerms()
    {
        var groups = GroupIndex.Create(Series.Create([1, 1, 2, 2], name: "school"), [1, 2]);
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var gaussian = new RegressionSpec(design, Response.Gaussian([1d, 2, 3, 4]), Link.Identity).WithVarying(groups, design);
        var binomial = new RegressionSpec(design, Response.Bernoulli([0, 1, 1, 0]), Link.Logit).WithVarying(groups, design);
        var poisson = new RegressionSpec(design, Response.Poisson([2, 1, 1, 0]), Link.Log).WithVarying(groups, design);
        Assert.Throws<ArgumentException>(
            () => GeneralizedLinearModel.Fit(gaussian, TestContext.Current.CancellationToken).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitGaussian(gaussian).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitBinomial(binomial).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitPoisson(poisson).GetFitOrThrow());
    }
}
