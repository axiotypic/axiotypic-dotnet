// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks what an observed response keeps about the regression that declared it.</summary>
public class RegressionPartsTests
{
    [Fact]
    public void AMixedRegressionKeepsEachPart()
    {
        var age = Series.Create([-1d, -1, 0, 1], name: "age");
        var school = Series.Create(["B", "A", "A", "B"], name: "school", categories: new CategorySet<string>(["A", "B"]));
        var trials = Series.Create([4, 5, 6, 7], name: "trials");
        var spec = Binomial(Series.Create([3, 4, 5, 6], name: "passed"), trials).On(Intercept + age + (Intercept | school));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        var extra = model.Parameter("extra", new Normal(0, 1));
        model.Observe("y", spec, beta, additionalPredictor: extra, varying: [effects]);

        var parts = Parts(model);
        Assert.Equal(("passed", "trials", Family.Binomial, Link.Logit), (parts.Response, parts.Trials, parts.Family, parts.Link));
        Assert.Equal((OffsetKind.None, null), (parts.Offset, parts.OffsetName));
        Assert.Same(spec.Design.Schema, parts.Design);
        Assert.Same(beta, parts.Coefficients);
        Assert.Same(effects, Assert.Single(parts.Varying));
        Assert.Same(extra, parts.AdditionalPredictor);
        Assert.Null(parts.StandardDeviation);
    }

    [Fact]
    public void AGaussianRegressionKeepsItsStandardDeviationAndOffset()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 2]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0.1, 0.9, 3.2]), Link.Identity, Offset.Fixed([1.0, 2, 3]));
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var noise = model.Parameter("noise", new HalfNormal(1));
        model.Observe("y", spec, beta, noise);

        var parts = Parts(model);
        Assert.Equal((Family.Gaussian, Link.Identity, null), (parts.Family, parts.Link, parts.Trials));
        Assert.Equal((OffsetKind.Fixed, spec.Offset!.Name), (parts.Offset, parts.OffsetName));
        Assert.Same(noise, parts.StandardDeviation);
        Assert.Null(parts.AdditionalPredictor);
        Assert.Empty(parts.Varying);
    }

    [Fact]
    public void ACountRegressionKeepsItsExposureInAScopeAndWithATarget()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var exposure = Offset.LogExposure(Series.Create([1.0, 2, 4], name: "hours"));
        var model = new Model();
        var scope = model.Scope("clinic");
        scope.Observe("visits", new RegressionSpec(design, Response.Poisson([1, 2, 5]), Link.Log, exposure),
            scope.Coefficients("beta", design.Schema, new Normal(0, 1)));
        Assert.Equal((OffsetKind.LogExposure, "hours", Family.Poisson), Summary());

        // Naming the rows makes a new record of the observations.
        model.IdentifyObservations(new ObservationTarget("clinic.visits", ["a", "b", "c"], "visits", "known hours"));
        Assert.Equal((OffsetKind.LogExposure, "hours", Family.Poisson), Summary());

        (OffsetKind, string?, Family) Summary() => (Parts(model).Offset, Parts(model).OffsetName, Parts(model).Family);
    }

    [Fact]
    public void OtherLikelihoodsHaveNoRegression()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        model.Observe("a", new Normal(mean, 1), [0.4]);
        Assert.Null(model.LastObservation.Regression);
        model.Observe("b", new Binomial(Functions.Logistic(mean)), Response.Binomial([1], 2));
        Assert.Null(model.LastObservation.Regression);
        Assert.False(model.LastObservation.ScoresOnly);
        model.ObserveLogLikelihoods("c", -mean * mean, LikelihoodKind.Density, [1]);
        Assert.Null(model.LastObservation.Regression);
        Assert.True(model.LastObservation.ScoresOnly);
    }

    private static RegressionParts Parts(Model model) => model.LastObservation.Regression!;
}
