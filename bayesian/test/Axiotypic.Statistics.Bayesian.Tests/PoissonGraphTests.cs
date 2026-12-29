// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PoissonGraphTests
{
    [Fact]
    public void CountConstantsExposureAndGradientAgreeWithHandCalculation()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Poisson([0, 4]), Link.Log, Offset.LogExposure([1d, 2]));
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("events", spec, beta);
        var gradient = new double[2];
        var target = model.Compile();
        var logJoint = target.Evaluate([0, 0], gradient);
        Assert.Equal(4 * Math.Log(2) - 3 - Math.Log(24) - Math.Log(2 * Math.PI), logJoint, 12);
        Assert.Equal(1, gradient[0], 12);
        Assert.Equal(3, gradient[1], 12);
        model.AddLogDensity(Functions.Sum(spec.PredictMean(design, beta, Offset.LogExposure([2d, 4]))));
        Assert.Equal(logJoint + 6, model.Compile().Evaluate([0, 0], gradient), 12);
        Assert.Equal(7, gradient[0], 12);
        Assert.Equal(5, gradient[1], 12);
        Assert.Equal(double.NegativeInfinity, target.Evaluate([1000, 0], gradient));
        Assert.All(gradient, x => Assert.True(double.IsNaN(x)));
    }

    [Fact]
    public void LogRateAvoidsTakingTheLogOfAnUnderflowedMean()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Poisson([0, 1]), Link.Log, Offset.Fixed([-1000d, -1000]));
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var missing = new RegressionSpec(design, Response.Poisson<double>([0, double.NaN]), Link.Log);
        Assert.Throws<ArgumentException>(() => model.Observe("events", missing, beta));
        model.Observe("events", spec, beta);
        var gradient = new double[1];
        Assert.Equal(-1000 - 0.5 * Math.Log(2 * Math.PI), model.Compile().Evaluate([0], gradient), 11);
        Assert.Equal(1, gradient[0]);
    }
}
