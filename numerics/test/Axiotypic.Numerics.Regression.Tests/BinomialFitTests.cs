// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modelling;
using static Axiotypic.Modelling.Formulas.SeriesFormula;

namespace Axiotypic.Numerics.Regression;

public sealed class BinomialFitTests
{
    private static RegressionSpec Example(Coding? coding = null)
    {
        var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
        var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
            name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
        var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
        return Binomial(hits, 10).On(Intercept + Continuous(age, Centre.Mean) * Categorical(group, coding));
    }

    [Fact]
    public void GroupedInteractionMatchesRGlm()
    {
        // R 4.6.2, glm(cbind(hits, 10-hits) ~ I(age-10)*group, family=binomial(),
        //             control=glm.control(epsilon=1e-13)). See the regression README.
        var spec = Example();
        var fit = GeneralizedLinearModel.Fit(spec);
        Assert.Equal(FitStatus.Success, fit.Status);
        var binomial = Assert.IsType<BinomialFit>(fit);
        Assert.Equal(9, fit.ObservationCount);
        Assert.Equal(6, fit.Rank);
        Assert.Equal(3, fit.DegreesOfFreedom);
        Assert.InRange(fit.Iterations, 1, 10);
        Close([-0.8788215473451216, 0.2435209879765875, 0.8788215473451216, 1.3367902981400723,
            0.1801279422170142, 0.2012852332562157], fit.Coefficients.AsReadOnlySpan());
        Close([0.2032889786220144, 0.2934220427559711, 0.4032889786220146, 0.3, 0.5, 0.7,
            0.3937339015550517, 0.6125321968898966, 0.7937339015550516], fit.FittedValues);
        Assert.Equal(-0.0032889786220144, fit.Residuals[0], 11);
        Assert.Equal(0.01384901940922294, fit.Deviance, 11);
        Assert.Equal(-11.91617197044172, fit.LogLikelihood, 11);
        double[] variances = [0.16819235977020061, 0.06370093775106954, 0.31744609111348326,
            0.32798997740718122, 0.12322474727487838, 0.12721096441663335];
        for (var i = 0; i < variances.Length; i++)
        {
            Assert.Equal(variances[i], fit.Covariance[i, i], 9);
        }

        Assert.Equal(-0.06370093775106953, fit.Covariance[1, 5], 9);
        var interaction = fit.Schema.Interaction("age", "group");
        var slopes = Contrast.ForTerm(interaction);
        var joint = fit.WaldTest(slopes.EqualTo());
        Assert.Equal(2, joint.NumeratorDegreesOfFreedom);
        Assert.Null(joint.DenominatorDegreesOfFreedom);
        Assert.Equal(0.3874093594408039, joint.Statistic, 9);
        Assert.Equal(0.8239011830719726, joint.PValue, 9);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(interaction));
        Assert.Equal(4, reduced.Rank);
        Assert.Equal(0.3965262411520067, reduced.Deviance, 11);
        var comparison = LikelihoodRatioTest.Compare(reduced, fit);
        Assert.Equal(2, comparison.DegreesOfFreedom);
        Assert.Equal(0.3826772217427838, comparison.Statistic, 11);
        Assert.Equal(0.8258528980313647, comparison.PValue, 11);
        var estimate = fit.Estimate(slopes);
        Assert.Equal(binomial.GetCoefficientTest(4), estimate[0]);
        Assert.Equal(fit.Covariance[4, 5], estimate.Covariance[0, 1], 12);
        Assert.Null(estimate[0].DegreesOfFreedom);
        var interval = estimate[0].GetConfidenceInterval();
        Assert.Equal(estimate[0].Estimate + 1.959963984540054 * estimate[0].StandardError, interval.Upper, 11);
        var change = Contrast.Difference(spec.Design, 5, 2);
        Assert.Throws<ArgumentException>(() => fit.WaldTest(Contrast.Stack(change, change).EqualTo()));
        var estimateChange = fit.Estimate(change)[0];
        Assert.Equal(estimateChange.PValue, fit.WaldTest(change.EqualTo()).PValue, 12);
        Assert.Equal(1, fit.WaldTest(change.EqualTo([estimateChange.Estimate])).PValue, 12);
        Assert.Throws<ArgumentException>(() => LikelihoodRatioTest.Compare(fit, reduced));
        Assert.Throws<ArgumentException>(() => LikelihoodRatioTest.Compare(reduced, GeneralizedLinearModel.Fit(Example())));
    }

    [Fact]
    public void RecodingChangesCoefficientsAndPreservesProbabilities()
    {
        var spec = Example();
        var beta = spec.Design.Schema.BindCoefficients([0, 0.25, 1, -0.5, 0.5, -0.25]);
        var fixedMeans = spec.PredictMean(beta);
        Assert.Equal(0.30168248877690196, fixedMeans[5] - fixedMeans[2], 12);
        var fit = GeneralizedLinearModel.FitBinomial(spec);
        var recoded = GeneralizedLinearModel.FitBinomial(Example(Coding.Sum()));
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
    public void SeparationAndIncompleteFitsDoNotExposeEstimates()
    {
        Assert.Equal(FitStatus.Separated, Fit(Response.Bernoulli([1, 1])).Status);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var quasi = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Binomial([0, 1, 2], 2), Link.Logit));
        Assert.Equal(FitStatus.Separated, quasi.Status);
        var complete = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Bernoulli([0, 1, 1]), Link.Logit));
        Assert.Equal(FitStatus.Separated, complete.Status);
        var missing = Fit(Response.Binomial<double>([0, double.NaN], 1));
        Assert.Equal(FitStatus.MissingData, missing.Status);
        var limit = GeneralizedLinearModel.FitBinomial(Example(), maxIterations: 1);
        Assert.Equal(FitStatus.NotConverged, limit.Status);
        Assert.Equal(1, limit.Iterations);
        foreach (var failure in new[] { quasi, complete, missing, limit })
        {
            Assert.Throws<InvalidOperationException>(() => failure.Coefficients);
            Assert.Throws<InvalidOperationException>(() => failure.LogLikelihood);
            Assert.Throws<InvalidOperationException>(() => failure.Estimate(Contrast.ForColumn(failure.Schema.Columns[0])));
        }
    }

    [Fact]
    public void RankCheckUsesScaledColumnsWithOrWithoutAnIntercept()
    {
        var x = new[] { -1e-120, 1e-120 };
        var small = new DesignMatrixBuilder().Continuous("x", x).Build();
        var y = Response.Binomial([1, 3], 4);
        var fit = GeneralizedLinearModel.Fit(new RegressionSpec(small, y, Link.Logit));
        Assert.Equal(Math.Log(3), fit.Coefficients[0] * 1e-120, 12);
        var aliased = new DesignMatrixBuilder().Continuous("x", x).Continuous<double>("z", [-1, 1]).Build();
        var wide = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous<double>("z", [-1, 1]).Build();
        foreach (var design in new[] { aliased, wide })
        {
            Assert.Equal(FitStatus.RankDeficient, GeneralizedLinearModel.Fit(new RegressionSpec(design, y, Link.Logit)).Status);
        }
    }

    [Fact]
    public void SmallOpposingObservationPreventsSeparation()
    {
        var design = new DesignMatrixBuilder().Continuous<double>("x", [-1, 1e-16, 1]).Build();
        var spec = new RegressionSpec(design, Response.Bernoulli([0, 0, 1]), Link.Logit);
        var fit = GeneralizedLinearModel.Fit(spec);
        Assert.Equal(FitStatus.Success, fit.Status);
        Assert.Equal(Math.Log(4e16), fit.Coefficients[0], 10);
    }

    [Fact]
    public void ExtremeMisclassifiedRowsStillContributeToTheScore()
    {
        var fit = Fit(Response.Binomial([0, 2, 1], [1, 2, 10]), Offset.Fixed([1000d, -1000, 0]));
        Assert.Equal(FitStatus.Success, fit.Status);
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
        Assert.IsType<GaussianFit>(GeneralizedLinearModel.Fit(gaussian));
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitGaussian(spec));
        Assert.Throws<ArgumentException>(() => GeneralizedLinearModel.FitBinomial(gaussian));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneralizedLinearModel.FitBinomial(spec, maxIterations: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneralizedLinearModel.FitBinomial(spec, tolerance: double.NaN));
    }

    private static BinomialFit Fit(BinomialResponse response, Offset? offset = null)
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
