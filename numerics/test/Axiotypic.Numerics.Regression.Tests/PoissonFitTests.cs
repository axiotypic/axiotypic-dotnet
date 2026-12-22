// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modelling;
using static Axiotypic.Modelling.Formulas.SeriesFormula;

namespace Axiotypic.Numerics.Regression;

public sealed class PoissonFitTests
{
    private static RegressionSpec Example()
    {
        var y = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "y");
        var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
        var g = Series.Create([0d, 0, 0, 0, 1, 1, 1, 1], name: "g");
        return Poisson(y).On(Intercept + x + g, offset: Offset.LogExposure([1d, 2, 1, 1, 1, 2, 2, 1]));
    }

    [Fact]
    public void CountsWithUnequalExposuresMatchRGlm()
    {
        // R 4.6.2, glm(y ~ x + g + offset(log(time)), family=poisson(),
        //             control=glm.control(epsilon=1e-13)). See the regression guide.
        var spec = Example();
        var fit = Assert.IsType<PoissonFit>(GeneralizedLinearModel.Fit(spec));
        Assert.Equal(FitStatus.Success, fit.Status);
        Assert.Equal(3, fit.Rank);
        Assert.Equal(5, fit.DegreesOfFreedom);
        Assert.InRange(fit.Iterations, 1, 12);
        Assert.Equal(0.02378568214754, fit.Coefficients[0], 11);
        Assert.Equal(0.722648118475273, fit.Coefficients[1], 11);
        Assert.Equal(0.727696874625671, fit.Coefficients[2], 11);
        Assert.Equal(0.497150522618435, fit.FittedValues[0], 11);
        Assert.Equal(8.995988841608597, fit.FittedValues[7], 11);
        Assert.Equal(10 - fit.FittedValues[7], fit.Residuals[7]);
        Assert.Equal(0.163051082070079, fit.Covariance[0, 0], 9);
        Assert.Equal(-0.11235821760560, fit.Covariance[0, 2], 9);
        Assert.Equal(0.154619315632577, fit.Covariance[2, 2], 9);
        Assert.Equal(3.408314938082332, fit.Deviance, 11);
        Assert.Equal(-12.862463418998153, fit.LogLikelihood, 11);
        Assert.Equal(-0.7050890175137, fit.PearsonResiduals[0], 10);
        Assert.Equal(1.15663828420138, fit.DevianceResiduals[2], 10);
        Assert.Equal(-0.997146451248195, fit.DevianceResiduals[0], 10);
        Assert.Equal(0.6689612914198, fit.Leverage[7], 9);
        Assert.Equal(fit.Deviance, fit.DevianceResiduals.ToArray().Sum(x => x * x), 11);
        Assert.Equal(3, fit.Leverage.ToArray().Sum(), 12);
        var term = fit.Schema.Term("g");
        var reduced = GeneralizedLinearModel.Fit(spec.Without(term));
        Assert.Equal(7.15065040879541, reduced.Deviance, 11);
        var score = ScoreTest.Compare(reduced, spec);
        var lr = LikelihoodRatioTest.Compare(reduced, fit);
        var wald = fit.WaldTest(Contrast.ForTerm(term).EqualTo());
        Assert.Equal(1, score.DegreesOfFreedom);
        Assert.Equal(3.5785456422053, score.Statistic, 9);
        Assert.Equal(3.7423354707131, lr.Statistic, 10);
        Assert.Equal(0.064223390752608, wald.PValue, 8);
        Assert.Equal(fit.GetCoefficientTest(2).PValue, wald.PValue, 11);
        Assert.True(lr.PValue < score.PValue && score.PValue < wald.PValue);
        Assert.Throws<ArgumentException>(() => ScoreTest.Compare(reduced, Example()));
        Assert.Throws<ArgumentException>(() => ScoreTest.Compare(fit, spec));
    }

    [Fact]
    public void ScoreTestUsesTheRestrictedFitEvenWhenTheLargerFitHasNoFiniteMaximum()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Poisson([0, 4]), Link.Log);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")));
        Assert.Equal(4, ScoreTest.Compare(reduced, spec).Statistic, 12);
        var full = GeneralizedLinearModel.FitPoisson(spec);
        Assert.Equal(FitStatus.Separated, full.Status);
        Assert.Throws<InvalidOperationException>(() => full.Coefficients);
        Assert.Throws<InvalidOperationException>(() => LikelihoodRatioTest.Compare(reduced, full));
    }

    [Fact]
    public void BinomialScoreIsPearsonsStatisticWithoutContinuityCorrection()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("g", [0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([3, 7], 10), Link.Logit);
        var reduced = GeneralizedLinearModel.FitBinomial(spec.Without(design.Schema.Term("g")));
        var score = ScoreTest.Compare(reduced, spec);
        int[] cells = [3, 7, 7, 3];
        var table = new ReadOnlyTensorSpan<int>(cells, [2, 2]);
        Assert.Equal(3.2, score.Statistic, 12);
        Assert.Equal(ChiSquaredTest.Independence(table, continuityCorrection: false).Statistic, score.Statistic, 12);
        Assert.Equal(score.Statistic, reduced.PearsonResiduals.ToArray().Sum(x => x * x), 12);
        Assert.Equal(reduced.Deviance, reduced.DevianceResiduals.ToArray().Sum(x => x * x), 12);
    }

    [Fact]
    public void RatesCanBePredictedOverDifferentExposures()
    {
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Poisson([0, 4, 8]), Link.Log, Offset.LogExposure([1d, 2, 3]));
        var fit = GeneralizedLinearModel.FitPoisson(spec);
        Assert.Equal(Math.Log(2), fit.Coefficients[0], 12);
        Assert.Equal(1d / 12, fit.Covariance[0, 0], 12);
        var doubled = fit.PredictMean(design, Offset.LogExposure([2d, 4, 6]));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(2 * fit.FittedValues[i], doubled[i], 12);
        }

        Assert.Throws<ArgumentException>(() => fit.PredictMean(design));
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitBinomial(spec));
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitGaussian(spec));
    }

    [Fact]
    public void ThroughOriginSaturationAndExtremeOffsetsAreStable()
    {
        var single = new DesignMatrixBuilder().Continuous<double>("x", [2]).Build();
        var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(single, Response.Poisson([4]), Link.Log));
        Assert.Equal(Math.Log(2), fit.Coefficients[0], 12);
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.Equal(0, fit.Deviance, 12);
        Assert.Equal(1.0 / 16, fit.Covariance[0, 0], 12);
        var shifted = GeneralizedLinearModel.FitPoisson(new RegressionSpec(single, Response.Poisson([4]),
            Link.Log, Offset.Fixed([1000d])));
        Assert.Equal(Math.Log(2) - 500, shifted.Coefficients[0], 10);
        var intercept = new DesignMatrixBuilder(1).Intercept().Build();
        var huge = GeneralizedLinearModel.FitPoisson(new RegressionSpec(intercept, Response.Poisson([int.MaxValue]), Link.Log));
        Assert.Equal(-11.66271983168980, huge.LogLikelihood, 10);
        var extremes = new RegressionSpec(new DesignMatrixBuilder(2).Intercept().Build(),
            Response.Poisson([1, 1]), Link.Log, Offset.Fixed([-1000d, 1000]));
        var rate = GeneralizedLinearModel.FitPoisson(extremes);
        Assert.Equal(Math.Log(2) - 1000, rate.Coefficients[0], 10);
        Assert.Equal(2 * Math.Log(2) - 2002, rate.LogLikelihood, 10);
    }

    [Fact]
    public void MissingRankSeparatedAndIterationFailuresWithholdInference()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var zeros = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Poisson([0, 0]), Link.Log));
        Assert.Equal(FitStatus.Separated, zeros.Status);
        var missing = new RegressionSpec(design, Response.Poisson<double>([1, double.NaN]), Link.Log);
        Assert.Equal(FitStatus.MissingData, GeneralizedLinearModel.Fit(missing).Status);
        var singular = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [2, 2]).Build();
        var spec = new RegressionSpec(singular, Response.Poisson([1, 2]), Link.Log);
        Assert.Equal(FitStatus.RankDeficient, GeneralizedLinearModel.Fit(spec).Status);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(singular.Schema.Term("x")));
        Assert.Throws<ArgumentException>(() => ScoreTest.Compare(reduced, spec));
        var limited = GeneralizedLinearModel.FitPoisson(Example(), maxIterations: 1);
        Assert.Equal(FitStatus.NotConverged, limited.Status);
        Assert.Throws<InvalidOperationException>(() => limited.GetCoefficientTest(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneralizedLinearModel.FitPoisson(Example(), tolerance: 0));
    }
}
