// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class BinomialGraphTests
{
    [Fact]
    public void GroupedLikelihoodIncludesTheCountConstantsAndOffsetsOnce()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([2, 3], [4, 5]), Link.Logit, Offset.Fixed([1d, -1]));
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("hits", spec, beta);
        var gradient = new double[2];
        var density = model.Compile().Evaluate([0, 1], gradient);
        Assert.Equal(Math.Log(60) - 9 * Math.Log(2) - 0.5 - Math.Log(2 * Math.PI), density, 12);
        Assert.Equal([0.5, -0.5], gradient);
        model.AddLogDensity(Functions.Sum(spec.PredictMean(beta)));
        var withMeans = model.Compile().Evaluate([0, 1], gradient);
        Assert.Equal(1, withMeans - density, 12);
        Assert.Equal([1, -0.5], gradient);
    }

    [Fact]
    public void ExtremeLogOddsKeepFiniteLogMassAndGradients()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Bernoulli([1, 0]), Link.Logit, Offset.Fixed([-1000d, 1000]));
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("y", spec, beta);
        var gradient = new double[1];
        Assert.Equal(-2000 - 0.5 * Math.Log(2 * Math.PI), model.Compile().Evaluate([0], gradient), 11);
        Assert.Equal(0, gradient[0]);
    }

    [Fact]
    public void InvalidObservationsDoNotReserveTheLikelihoodName()
    {
        var design = new DesignMatrixBuilder(1).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Bernoulli([1]), Link.Logit);
        var missing = new RegressionSpec(design, Response.Bernoulli<double>([double.NaN]), Link.Logit);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var other = new Model().Coefficients("beta", design.Schema, new Normal(0, 1));
        Assert.Throws<ArgumentException>(() => model.Observe("hits", missing, beta));
        Assert.Throws<ArgumentException>(() => model.Observe("hits", spec, other));
        model.Observe("hits", spec, beta);
    }
}
