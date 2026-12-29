// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

public sealed class BinomialFitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RegressionSpec Example(Coding? coding = null)
    {
        var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
        var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
            name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
        var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
        return Binomial(hits, 10).On(Intercept + Continuous(age, Center.Mean) * Categorical(group, coding));
    }

    [Fact]
    public void ContraceptiveUseMatchesThePublishedTests()
    {
        // Tables 3.2 and 3.4 of Rodríguez (2007), https://grodri.github.io/glms/notes/c3.pdf. Sections 3.3 and 3.4 print every
        // result that this test expects. They also give 73.9 as the square of 8.54, but that is 72.9, so it is not used here.
        var desire = Compare([219, 288], [972, 635], builder => builder.Categorical<int>("desire", [0, 1], [0, 1]));
        Assert.Equal(1.049, desire.Fit.Coefficients[1], 3);
        Assert.Equal(91.7, desire.Ratio.Statistic, 1);
        Assert.Equal(89.8, desire.Wald.Statistic, 1);
        Assert.Equal(92.6, desire.Score.Statistic, 1);

        int[] users = [72, 105, 237, 93];
        int[] women = [397, 404, 612, 194];
        var age = Compare(users, women, builder => builder.Categorical<int>("age", [0, 1, 2, 3], [0, 1, 2, 3]));
        Assert.Equal(3, age.Ratio.DegreesOfFreedom);
        Assert.Equal(79.2, age.Ratio.Statistic, 1);
        Assert.Equal(74.4, age.Wald.Statistic, 1);

        var trend = Compare(users, women, builder => builder.Continuous<double>("age", [20, 27.5, 35, 45]));
        Assert.Equal(2.40, trend.Fit.Deviance, 2);
        Assert.Equal(76.8, trend.Ratio.Statistic, 1);
        Assert.Equal(8.54, trend.Fit.GetCoefficientTest(1).Statistic, 2);

        static (BinomialFit Fit, LikelihoodRatioTest Ratio, WaldTestResult Wald, ScoreTest Score) Compare(
            int[] successes, int[] trials, Func<DesignMatrixBuilder, DesignMatrixBuilder> add)
        {
            var design = add(new DesignMatrixBuilder().Intercept()).Build();
            var term = design.Schema.Terms[1];
            var spec = new RegressionSpec(design, Response.Binomial(successes, trials), Link.Logit);
            var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
            var reduced = GeneralizedLinearModel.FitBinomial(spec.Without(term)).GetFitOrThrow();
            return (fit, LikelihoodRatioTest.Compare(reduced, fit), fit.WaldTest(Contrast.ForTerm(term).EqualTo()),
                ScoreTest.Compare(reduced, spec));
        }
    }

    [Fact]
    public void GroupedInteractionMatchesRGlm()
    {
        var reference = ModelReference.Linear("binomial");
        var spec = Example();
        var fit = GeneralizedLinearModel.Fit(spec, Token).GetFitOrThrow();
        var binomial = Assert.IsType<BinomialFit>(fit);
        Assert.Equal(9, fit.ObservationCount);
        Assert.Equal(6, fit.Rank);
        Assert.Equal(3, fit.DegreesOfFreedom);
        Assert.InRange(fit.Iterations, 1, 10);
        reference.CheckVector("coefficients", fit.Coefficients.AsReadOnlySpan(), 5e-11);
        reference.CheckVector("fittedValues", fit.FittedValues, 5e-11);
        reference.CheckVector("responseResiduals", fit.Residuals, 5e-12);
        reference.Check("deviance", fit.Deviance, 5e-12);
        reference.Check("logLikelihood", fit.LogLikelihood, 5e-12);
        reference.CheckMatrix("covariance", fit.Covariance, 5e-10);
        var interaction = fit.Schema.Interaction("age", "group");
        var slopes = Contrast.ForTerm(interaction);
        var joint = fit.WaldTest(slopes.EqualTo());
        Assert.Equal(2, joint.NumeratorDegreesOfFreedom);
        Assert.Null(joint.DenominatorDegreesOfFreedom);
        reference.Check("wald.statistic", joint.Statistic, 5e-10);
        reference.Check("wald.pValue", joint.PValue, 5e-10);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(interaction), Token).GetFitOrThrow();
        Assert.Equal(4, reduced.Rank);
        reference.Check("reducedDeviance", reduced.Deviance, 5e-12);
        var comparison = LikelihoodRatioTest.Compare(reduced, fit);
        Assert.Equal(2, comparison.DegreesOfFreedom);
        reference.Check("likelihoodRatio.statistic", comparison.Statistic, 5e-12);
        reference.Check("likelihoodRatio.pValue", comparison.PValue, 5e-12);
        var estimate = fit.Estimate(slopes);
        Assert.Equal(binomial.GetCoefficientTest(4), estimate[0]);
        Assert.Equal(fit.Covariance[4, 5], estimate.Covariance[0, 1], 12);
        Assert.Null(estimate[0].DegreesOfFreedom);
        var interval = estimate[0].GetConfidenceInterval();
        Assert.Equal(estimate[0].Estimate + reference.Number("normalQuantile") * estimate[0].StandardError, interval.Upper, 11);
        var change = Contrast.Difference(spec.Design, 5, 2);
        Assert.Throws<ArgumentException>(() => fit.WaldTest(Contrast.Stack(change, change).EqualTo()));
        var estimateChange = fit.Estimate(change)[0];
        // Group B less group A at age 12, which is two years above the mean.
        Assert.Equal(reference.Number("coefficients.2") + 2 * reference.Number("coefficients.4"), estimateChange.Estimate, 1e-9);
        Assert.Equal(estimateChange.PValue, fit.WaldTest(change.EqualTo()).PValue, 12);
        Assert.Equal(1, fit.WaldTest(change.EqualTo([estimateChange.Estimate])).PValue, 12);
        Assert.Throws<ArgumentException>(() => LikelihoodRatioTest.Compare(fit, reduced));
        Assert.Throws<ArgumentException>(
            () => LikelihoodRatioTest.Compare(reduced, GeneralizedLinearModel.Fit(Example(), Token).GetFitOrThrow()));
    }

    [Fact]
    public void TheBuilderAndBothFormulasGiveTheSameFit()
    {
        // The LogisticRegression sample shows these three ways to write one model.
        var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
        var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
            name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
        var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
        var trials = Series.Create(Enumerable.Repeat(10, 9).ToArray(), name: "trials");
        var design = new DesignMatrixBuilder().Intercept().Continuous(age, center: Center.Mean).Categorical(group)
            .Interaction(age, group).Build();
        DataFrame frame = [age, group, hits, trials];
        var named = Formula.Binomial("hits", "trials").On(Formula.Intercept +
            (Formula.Continuous<double>("age", center: Center.Mean) * Formula.Categorical<string>("group")), Link.Logit);
        var expected = Results(Example());
        Close(expected, Results(new RegressionSpec(design, Response.Binomial(hits, trials), Link.Logit)));
        Close(expected, Results(named.Bind(frame)));

        static double[] Results(RegressionSpec spec)
        {
            var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
            var interaction = fit.Schema.Interaction("age", "group");
            var reduced = GeneralizedLinearModel.FitBinomial(spec.Without(interaction)).GetFitOrThrow();
            return
            [
                fit.Rank, reduced.Rank, fit.Deviance, fit.WaldTest(Contrast.ForTerm(interaction).EqualTo()).Statistic,
                LikelihoodRatioTest.Compare(reduced, fit).PValue, fit.PredictMean(spec.Design)[5],
                fit.Estimate(Contrast.Difference(spec.Design, 5, 2))[0].Estimate,
            ];
        }

        static void Close(double[] expected, double[] actual) =>
            Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-12));
    }

    [Fact]
    public void RecodingChangesCoefficientsAndPreservesProbabilities()
    {
        var spec = Example();
        var beta = spec.Design.Schema.BindCoefficients([0, 0.25, 1, -0.5, 0.5, -0.25]);
        var fixedMeans = spec.PredictMean(beta);
        Assert.Equal(0.30168248877690196, fixedMeans[5] - fixedMeans[2], 12);
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        var recoded = GeneralizedLinearModel.FitBinomial(Example(Coding.Sum())).GetFitOrThrow();
        Assert.NotEqual(fit.Coefficients[0], recoded.Coefficients[0]);
        Close(fit.FittedValues, recoded.FittedValues);
        Assert.Equal(fit.Deviance, recoded.Deviance, 12);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([12d, 12], name: "age"),
            ReadOnlySeries.Create(["A", "B"], name: "group")];
        Close([fit.FittedValues[2], fit.FittedValues[5]], fit.PredictMean(fit.Schema.Transform(frame)));
        Assert.Throws<ArgumentException>(() => fit.PredictMean(recoded.Specification.Design));
    }

    [Fact]
    public void GroupedAndExpandedDataGiveTheSameInformationButDifferentLikelihoodConstants()
    {
        var grouped = Fit(Response.Binomial([1, 2], [2, 6]));
        var expanded = Fit(Response.Bernoulli([0, 1, 1, 1, 0, 0, 0, 0]));
        Assert.Equal(Math.Log(3d / 5), grouped.Coefficients[0], 12);
        Assert.Equal(grouped.Coefficients[0], expanded.Coefficients[0], 12);
        Assert.Equal(8d / 15, grouped.Covariance[0, 0], 12);
        Assert.Equal(grouped.Covariance[0, 0], expanded.Covariance[0, 0], 12);
        Assert.Equal(Math.Log(30), grouped.LogLikelihood - expanded.LogLikelihood, 12);
        var saturated = Fit(Response.Binomial([3], 8));
        Assert.Equal(0, saturated.DegreesOfFreedom);
        Assert.Equal(0, saturated.Deviance, 12);
        Assert.Equal(8d / 15, saturated.Covariance[0, 0], 12);
    }

    [Fact]
    public void ExtremeOffsetsAndUnbalancedCounts()
    {
        var fit = Fit(Response.Binomial([2, 5, 8], 10), Offset.Fixed([1000d, 1000, 1000]));
        Assert.Equal(-1000, fit.Coefficients[0], 10);
        Assert.Throws<ArgumentException>(() => fit.PredictMean(fit.Specification.Design));
        Close([0, 0.5, 1], fit.PredictMean(fit.Specification.Design, Offset.Fixed([0d, 1000, 2000])));
        var tails = Fit(Response.Bernoulli([0, 1, 0, 1]), Offset.Fixed([-1000d, 1000, 0, 0]));
        Assert.Equal(-2 * Math.Log(2), tails.LogLikelihood, 12);
        Assert.Equal(2, tails.Covariance[0, 0], 12);
        var rare = Fit(Response.Binomial([int.MaxValue - 1], int.MaxValue));
        Assert.Equal(Math.Log(int.MaxValue - 1), rare.Coefficients[0], 10);
        Assert.Equal(-1, rare.LogLikelihood, 8);
    }

    [Fact]
    public void SeparationAndIncompleteFitsGiveTheReason()
    {
        Assert.IsType<Separated>(TryFit(Response.Bernoulli([1, 1])).Value);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var quasi = GeneralizedLinearModel.Fit(
            new RegressionSpec(design, Response.Binomial([0, 1, 2], 2), Link.Logit), Token).Value;
        Assert.IsType<Separated>(quasi);
        var complete = GeneralizedLinearModel.Fit(
            new RegressionSpec(design, Response.Bernoulli([0, 1, 1]), Link.Logit), Token).Value;
        Assert.IsType<Separated>(complete);
        var missing = Assert.IsType<MissingData>(TryFit(Response.Binomial<double>([0, double.NaN], 1)).Value);
        Assert.Equal(1, Assert.Single(missing.Observations).Row);
        Assert.Equal(new NotConverged(1), GeneralizedLinearModel.FitBinomial(Example(), maxIterations: 1).Value);
    }

    [Fact]
    public void RankCheckUsesScaledColumnsWithOrWithoutAnIntercept()
    {
        var x = new[] { -1e-120, 1e-120 };
        var small = new DesignMatrixBuilder().Continuous("x", x).Build();
        var y = Response.Binomial([1, 3], 4);
        var fit = GeneralizedLinearModel.Fit(new RegressionSpec(small, y, Link.Logit), Token).GetFitOrThrow();
        Assert.Equal(Math.Log(3), fit.Coefficients[0] * 1e-120, 12);
        var aliased = new DesignMatrixBuilder().Continuous("x", x).Continuous<double>("z", [-1, 1]).Build();
        var wide = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous<double>("z", [-1, 1]).Build();
        foreach (var design in new[] { aliased, wide })
        {
            Assert.IsType<RankDeficient>(
                GeneralizedLinearModel.Fit(new RegressionSpec(design, y, Link.Logit), Token).Value);
        }
    }

    [Fact]
    public void SmallOpposingObservationPreventsSeparation()
    {
        var design = new DesignMatrixBuilder().Continuous<double>("x", [-1, 1e-16, 1]).Build();
        var spec = new RegressionSpec(design, Response.Bernoulli([0, 0, 1]), Link.Logit);
        var fit = GeneralizedLinearModel.Fit(spec, Token).GetFitOrThrow();
        Assert.Equal(Math.Log(4e16), fit.Coefficients[0], 10);
    }

    [Fact]
    public void ExtremeMisclassifiedRowsStillContributeToTheScore()
    {
        var fit = Fit(Response.Binomial([0, 2, 1], [1, 2, 10]), Offset.Fixed([1000d, -1000, 0]));
        // -1 + 2 + 1 - 10 * p = 0 in the representable range.
        Assert.Equal(Math.Log(0.25), fit.Coefficients[0], 10);
        Assert.True(double.IsFinite(fit.Deviance));
        Assert.True(double.IsFinite(fit.LogLikelihood));
    }

    [Fact]
    public void TypedFitsCheckTheFamilyAndIterationControls()
    {
        var spec = Example();
        var gaussian = new RegressionSpec(spec.Design, Response.Gaussian(new double[9]), Link.Identity);
        Assert.IsType<GaussianFit>(GeneralizedLinearModel.Fit(gaussian, Token).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitBinomial(gaussian).GetFitOrThrow());
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneralizedLinearModel.FitBinomial(spec, maxIterations: 0).GetFitOrThrow());
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneralizedLinearModel.FitBinomial(spec, tolerance: double.NaN).GetFitOrThrow());
    }

    [Fact]
    public void ARowWithoutTrialsIsRefusedByItsNumber()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3, 4]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([2, 0, 3, 0, 5], [6, 0, 6, 0, 6]), Link.Logit);
        Refused(() => GeneralizedLinearModel.Fit(spec));
        Refused(() => GeneralizedLinearModel.FitBinomial(spec));
        var groups = new DesignMatrixBuilder(5).Intercept().Build();
        var mixed = spec.WithVarying(GroupIndex.Create(Series.Create([1, 1, 2, 2, 3], name: "g"), [1, 2, 3]), groups);
        Refused(() => GeneralizedLinearMixedModel.Fit(mixed));

        var rows = spec.SelectRows([0, 2, 4]);
        Assert.Equal(3, GeneralizedLinearModel.FitBinomial(rows).GetFitOrThrow().ObservationCount);

        static void Refused(Action fit)
        {
            var error = Assert.Throws<ArgumentException>("spec", fit);
            Assert.Contains("row 1 has no trials", error.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static BinomialFit Fit(BinomialResponse response, Offset? offset = null)
        => TryFit(response, offset).GetFitOrThrow();

    private static FitResult<BinomialFit> TryFit(BinomialResponse response, Offset? offset = null)
        => GeneralizedLinearModel.FitBinomial(new RegressionSpec(
            new DesignMatrixBuilder(response.Count).Intercept().Build(), response, Link.Logit, offset));

    private static void Close(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 10);
        }
    }
}
