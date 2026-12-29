// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

public sealed class PoissonFitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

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
        var reference = ModelReference.Linear("poisson");
        var spec = Example();
        var fit = Assert.IsType<PoissonFit>(GeneralizedLinearModel.Fit(spec, Token).GetFitOrThrow());
        Assert.Equal(3, fit.Rank);
        Assert.Equal(5, fit.DegreesOfFreedom);
        Assert.InRange(fit.Iterations, 1, 12);
        reference.CheckVector("coefficients", fit.Coefficients.AsReadOnlySpan(), 5e-12);
        reference.CheckVector("fittedValues", fit.FittedValues, 5e-12);
        Assert.Equal(10 - fit.FittedValues[7], fit.Residuals[7]);
        reference.CheckMatrix("covariance", fit.Covariance, 5e-10);
        reference.Check("deviance", fit.Deviance, 5e-12);
        reference.Check("logLikelihood", fit.LogLikelihood, 5e-12);
        reference.CheckVector("pearsonResiduals", fit.PearsonResiduals, 5e-11);
        reference.CheckVector("devianceResiduals", fit.DevianceResiduals, 5e-11);
        reference.CheckVector("leverage", fit.Leverage, 5e-10);
        Assert.Equal(fit.Deviance, fit.DevianceResiduals.ToArray().Sum(x => x * x), 11);
        Assert.Equal(3, fit.Leverage.ToArray().Sum(), 12);
        var term = fit.Schema.Term("g");
        var reduced = GeneralizedLinearModel.Fit(spec.Without(term), Token).GetFitOrThrow();
        reference.Check("reducedDeviance", reduced.Deviance, 5e-12);
        var score = ScoreTest.Compare(reduced, spec);
        var lr = LikelihoodRatioTest.Compare(reduced, fit);
        var wald = fit.WaldTest(Contrast.ForTerm(term).EqualTo());
        Assert.Equal(1, score.DegreesOfFreedom);
        reference.Check("score.statistic", score.Statistic, 5e-10);
        reference.Check("score.pValue", score.PValue, 5e-11);
        reference.Check("likelihoodRatio.statistic", lr.Statistic, 5e-11);
        reference.Check("likelihoodRatio.pValue", lr.PValue, 5e-12);
        reference.Check("wald.statistic", wald.Statistic, 5e-10);
        reference.Check("wald.pValue", wald.PValue, 5e-9);
        Assert.Equal(fit.GetCoefficientTest(2).PValue, wald.PValue, 11);
        Assert.True(lr.PValue < score.PValue && score.PValue < wald.PValue);
        Assert.Throws<ArgumentException>(() => ScoreTest.Compare(reduced, Example()));
        Assert.Throws<ArgumentException>(() => ScoreTest.Compare(fit, spec));
    }

    [Fact]
    public void TheBuilderAndBothFormulasGiveTheSameFitAndBootstraps()
    {
        // The PoissonRegression sample shows these three ways to write one model.
        var y = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "y");
        var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
        var g = Series.Create([0d, 0, 0, 0, 1, 1, 1, 1], name: "g");
        var time = Series.Create([1d, 2, 1, 1, 1, 2, 2, 1], name: "time");
        var design = new DesignMatrixBuilder().Intercept().Continuous(x).Continuous(g).Build();
        DataFrame frame = [y, x, g, time];
        var named = Formula.Poisson("y").On(Formula.Intercept + Formula.Continuous<double>("x") + Formula.Continuous<double>("g"),
            offset: Formula.LogExposure("time"));
        var expected = Results(Example());
        Close(expected, Results(new RegressionSpec(design, Response.Poisson(y), Link.Log, Offset.LogExposure(time))));
        Close(expected, Results(named.Bind(frame)));

        static double[] Results(RegressionSpec spec)
        {
            var reference = ModelReference.Linear("poisson");
            var fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
            var group = fit.Schema.Term("g");
            var reduced = GeneralizedLinearModel.FitPoisson(spec.Without(group)).GetFitOrThrow();
            var bootstrap = ParametricBootstrapTest.Compare(reduced, fit, replicates: 32, seed: 173, cancellationToken: Token);
            var pairs = PairsBootstrap.ConfidenceIntervals(fit, replicates: 64, seed: 173, contrast: Contrast.ForTerm(group),
                cancellationToken: Token);
            reference.Check("likelihoodRatio.statistic", bootstrap.Statistic, 5e-11);
            reference.Check("coefficients.2", pairs.Intervals[0].Estimate, 5e-12);
            Assert.True(double.IsNaN(pairs.Intervals[0].Lower));
            return
            [
                fit.Deviance, ScoreTest.Compare(reduced, spec).Statistic, LikelihoodRatioTest.Compare(reduced, fit).Statistic,
                fit.FittedValues[7], fit.Leverage[7], bootstrap.Failed, bootstrap.Extreme, bootstrap.PValue, pairs.Failed,
            ];
        }

        static void Close(double[] expected, double[] actual) =>
            Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-12));
    }

    [Fact]
    public void TheLogRateRatioOfTwoGroupsIsTheLogOfTheRatioOfTheirCounts()
    {
        // The groups have 12 rows each, with the same exposure, and record 30 and 52 events.
        var counts = Series.Create([2, 1, 3, 4, 2, 1, 5, 2, 3, 4, 2, 1, 4, 5, 3, 6, 4, 3, 2, 7, 5, 4, 3, 6], name: "events");
        var treated = Series.Create(Enumerable.Range(0, 24).Select(i => i < 12 ? 0d : 1).ToArray(), name: "treated");
        var fit = GeneralizedLinearModel.FitPoisson(Poisson(counts).On(Intercept + treated)).GetFitOrThrow();
        var pairs = PairsBootstrap.ConfidenceIntervals(fit, replicates: 199, seed: 173,
            contrast: Contrast.ForTerm(fit.Schema.Term("treated")), cancellationToken: Token);
        Assert.Equal(Math.Log(52.0 / 30), pairs.Intervals[0].Estimate, 1e-9);
        Assert.Equal(0, pairs.Failed);
    }

    [Fact]
    public void TheContingencyTableMatchesThePublishedAnalysis()
    {
        // Table 4 and section 3.2 of Nelder and Wedderburn (1972), https://doi.org/10.2307/2344614. Each group of four
        // counts is an age group, with the ratings 4, 3, 2 and 1. The paper prints every result that this test expects.
        int[] boys = [7, 3, 4, 7, 13, 11, 15, 10, 7, 11, 9, 23, 10, 12, 9, 28, 3, 4, 5, 32];
        var ages = Enumerable.Range(0, 20).Select(i => i / 4 - 2).ToArray();
        var ratings = Enumerable.Range(0, 20).Select(i => 4 - i % 4).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Categorical("age", ages, [-2, -1, 0, 1, 2])
            .Categorical("rating", ratings, [4, 3, 2, 1])
            .Continuous("trend", ages.Zip(ratings, (age, rating) => (double)(age * rating)).ToArray()).Build();
        var spec = new RegressionSpec(design, Response.Poisson(boys), Link.Log);
        var fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
        var reduced = GeneralizedLinearModel.FitPoisson(spec.Without(design.Schema.Term("trend"))).GetFitOrThrow();
        Assert.Equal(-0.205, fit.Coefficients[8], 3);
        Assert.Equal(14.08, fit.Deviance, 2);
        Assert.Equal(11, fit.DegreesOfFreedom);
        Assert.Equal(32.46, reduced.Deviance, 2);
        Assert.Equal(18.38, LikelihoodRatioTest.Compare(reduced, fit).Statistic, 2);
    }

    [Fact]
    public void ScoreTestUsesTheRestrictedFitEvenWhenTheLargerFitHasNoFiniteMaximum()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Poisson([0, 4]), Link.Log);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), Token).GetFitOrThrow();
        Assert.Equal(4, ScoreTest.Compare(reduced, spec).Statistic, 12);
        Assert.IsType<Separated>(GeneralizedLinearModel.FitPoisson(spec).Value);
    }

    [Fact]
    public void BinomialScoreIsPearsonsStatisticWithoutContinuityCorrection()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("g", [0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([3, 7], 10), Link.Logit);
        var reduced = GeneralizedLinearModel.FitBinomial(spec.Without(design.Schema.Term("g"))).GetFitOrThrow();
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
        var fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
        Assert.Equal(Math.Log(2), fit.Coefficients[0], 12);
        Assert.Equal(1d / 12, fit.Covariance[0, 0], 12);
        var doubled = fit.PredictMean(design, Offset.LogExposure([2d, 4, 6]));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(2 * fit.FittedValues[i], doubled[i], 12);
        }

        Assert.Throws<ArgumentException>(() => fit.PredictMean(design));
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow());
    }

    [Fact]
    public void ThroughOriginSaturationAndExtremeOffsetsAreStable()
    {
        var single = new DesignMatrixBuilder().Continuous<double>("x", [2]).Build();
        var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(single, Response.Poisson([4]), Link.Log)).GetFitOrThrow();
        Assert.Equal(Math.Log(2), fit.Coefficients[0], 12);
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.Equal(0, fit.Deviance, 12);
        Assert.Equal(1.0 / 16, fit.Covariance[0, 0], 12);
        var shifted = GeneralizedLinearModel.FitPoisson(new RegressionSpec(single, Response.Poisson([4]),
            Link.Log, Offset.Fixed([1000d]))).GetFitOrThrow();
        Assert.Equal(Math.Log(2) - 500, shifted.Coefficients[0], 10);
        var intercept = new DesignMatrixBuilder(1).Intercept().Build();
        var huge = GeneralizedLinearModel.FitPoisson(new RegressionSpec(intercept, Response.Poisson([int.MaxValue]), Link.Log)).GetFitOrThrow();
        Assert.Equal(-11.66271983168980, huge.LogLikelihood, 10);
        var extremes = new RegressionSpec(new DesignMatrixBuilder(2).Intercept().Build(),
            Response.Poisson([1, 1]), Link.Log, Offset.Fixed([-1000d, 1000]));
        var rate = GeneralizedLinearModel.FitPoisson(extremes).GetFitOrThrow();
        Assert.Equal(Math.Log(2) - 1000, rate.Coefficients[0], 10);
        Assert.Equal(2 * Math.Log(2) - 2002, rate.LogLikelihood, 10);
    }

    [Fact]
    public void MissingRankSeparatedAndIterationFailuresGiveTheReason()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var zeros = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Poisson([0, 0]), Link.Log), Token);
        Assert.IsType<Separated>(zeros.Value);
        var missing = new RegressionSpec(design, Response.Poisson<double>([1, double.NaN]), Link.Log);
        Assert.IsType<MissingData>(GeneralizedLinearModel.Fit(missing, Token).Value);
        var singular = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [2, 2]).Build();
        var spec = new RegressionSpec(singular, Response.Poisson([1, 2]), Link.Log);
        Assert.IsType<RankDeficient>(GeneralizedLinearModel.Fit(spec, Token).Value);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(singular.Schema.Term("x")), Token).GetFitOrThrow();
        Assert.Throws<ArgumentException>(() => ScoreTest.Compare(reduced, spec));
        Assert.Equal(new NotConverged(1), GeneralizedLinearModel.FitPoisson(Example(), maxIterations: 1).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneralizedLinearModel.FitPoisson(Example(), tolerance: 0).GetFitOrThrow());
    }
}
