// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.MachineLearning.Bayesian;

public sealed class PosteriorPredictionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Rows(params double[] values) => [ReadOnlySeries.Create(values, name: "x")];

    private static Tensor<double> Coefficients() => Tensor.Create<double>([1, 0.5, -1, 0.25], [1, 2, 2]);

    private static RegressionSpec GaussianSpec()
    {
        var x = Series.Create([0d, 1, 2], name: "x");
        var y = Series.Create([1d, 2, 3], name: "y");
        return Gaussian(y).On(Intercept + x, offset: Offset.Fixed([1d, 0, 3]));
    }

    [Fact]
    public void FixedOffsetsApplyToEachDrawAndItsEntireReference()
    {
        var result = PosteriorShap.ExactFromCoefficients(GaussianSpec(), Coefficients(), Rows(0, 2), Rows(3, 3),
            PredictionScale.Mean, offsets: [-2, 5], cancellationToken: Token);
        Assert.Equal(12, result.EvaluationCount);
        Assert.Equal(0.5, result.Weights[0, 1]);
        Assert.Equal(-0.5, result.BaseValues[0, 0, 0]);
        Assert.Equal(6.5, result.BaseValues[0, 0, 1]);
        Assert.Equal(7.5, result.Predictions[0, 0, 1]);
        Assert.Equal(1, result.Values[0, 0, 1, 0]);
        Assert.Equal(0.5, result.Values[0, 1, 0, 0]);
        Assert.Equal(0.75, result.SummarizeContribution(0, 0).Mean, 1e-14);
        Assert.Equal(7, result.SummarizePrediction(1).Mean - result.SummarizePrediction(0).Mean, 1e-14);
    }

    [Fact]
    public void ThePosteriorMeanKeepsTheDifferenceBetweenOpposingDraws()
    {
        // The next double above 1e20 differs by 16384. The two equally weighted
        // intercepts leave half that difference in the mean.
        var beta = Tensor.Create<double>([-1e20, 0, Math.BitIncrement(1e20), 0], [1, 2, 2]);
        var result = PosteriorShap.ExactFromCoefficients(GaussianSpec(), beta, Rows(0), Rows(1),
            PredictionScale.Mean, offsets: [0], cancellationToken: Token);
        Assert.Equal(8192, result.SummarizeBaseValue(0).Mean);
        Assert.Equal(8192, result.SummarizePrediction(0).Mean);
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(double.MaxValue)]
    public void UnequalWeightsKeepTheMeanInRangeAtBothExtremes(double scale)
    {
        var beta = Tensor.Create<double>([-scale, 0, scale, 0], [1, 2, 2]);
        var weights = Tensor.Create<double>([1, 7], [1, 2]);
        var result = PosteriorShap.ExactFromCoefficients(GaussianSpec(), beta, Rows(0), Rows(1),
            PredictionScale.Mean, weights, offsets: [0], cancellationToken: Token);
        Assert.Equal(0.75 * scale, result.SummarizePrediction(0).Mean);
    }

    [Fact]
    public void ExposureScalesExpectedCountsAndLeavesUnitRatesUnchanged()
    {
        var x = Series.Create([0d, 1, 2], name: "x");
        var y = Series.Create([1, 2, 3], name: "y");
        var spec = Poisson(y).On(Intercept + x, offset: Offset.LogExposure([1d, 2, 3]));
        var beta = Coefficients();
        double[] exposure = [2, 7];
        PosteriorShapResult Explain(PredictionScale output, long limit = 12) =>
            PosteriorShap.ExactFromCoefficients(spec, beta, Rows(0, 2), Rows(3, 3), output,
                exposure: exposure, limits: new ShapLimits { MaxEvaluations = limit }, cancellationToken: Token);

        // At unit exposure both queries use the same two reference scores in each draw.
        var rate = Explain(PredictionScale.Rate, 8);
        var counts = Explain(PredictionScale.ExpectedCount);
        var predictor = Explain(PredictionScale.LinearPredictor);
        Assert.Equal(8, rate.EvaluationCount);
        Assert.Equal(12, counts.EvaluationCount);
        Assert.Equal(12, predictor.EvaluationCount);
        Assert.Throws<NotSupportedException>(() => Explain(PredictionScale.Rate, 7));
        for (var d = 0; d < 2; d++)
        {
            double Mean(double value) => Math.Exp(beta[0, d, 0] + value * beta[0, d, 1]);
            var baseline = (Mean(0) + Mean(2)) / 2;
            for (var row = 0; row < 2; row++)
            {
                Assert.Equal(baseline, rate.BaseValues[0, d, row], 1e-13);
                Assert.Equal(Mean(3), rate.Predictions[0, d, row], 1e-13);
                Assert.Equal(baseline * exposure[row], counts.BaseValues[0, d, row], 1e-13);
                Assert.Equal(Mean(3) * exposure[row], counts.Predictions[0, d, row], 1e-13);
                Assert.Equal((Mean(3) - baseline) * exposure[row], counts.Values[0, d, row, 0], 1e-13);
                Assert.Equal(Math.Log(Mean(3) * exposure[row]), predictor.Predictions[0, d, row], 1e-13);
                Assert.Equal(2 * beta[0, d, 1], predictor.Values[0, d, row, 0], 1e-13);
            }
        }

        Assert.Throws<ArgumentException>(() => PosteriorShap.ExactFromCoefficients(spec, beta, Rows(1), Rows(1),
            PredictionScale.Rate, exposure: [0], cancellationToken: Token));
    }

    [Fact]
    public void BinomialProbabilityUsesOneTrialAndExpectedSuccessesUseTheQueryTrials()
    {
        var x = Series.Create([0d, 1, 2], name: "x");
        var hits = Series.Create([1, 2, 3], name: "hits");
        var spec = Binomial(hits, 10).On(Intercept + x);
        var probability = PosteriorShap.ExactFromCoefficients(spec, Coefficients(), Rows(0), Rows(2, 2),
            PredictionScale.Probability, cancellationToken: Token);
        var successes = PosteriorShap.ExactFromCoefficients(spec, Coefficients(), Rows(0), Rows(2, 2),
            PredictionScale.ExpectedSuccesses, trials: [0, 17], cancellationToken: Token);
        Assert.Equal(0, successes.SummarizeContribution(0, 0).ProbabilityPositive);
        Assert.Contains("The base value varies between queries.", successes.ToString(), StringComparison.Ordinal);
        Assert.Contains("The posterior mean of the base value is", probability.ToString(), StringComparison.Ordinal);
        Assert.Equal(1 / (1 + Math.Exp(-2)), probability.Predictions[0, 0, 1], 1e-14);
        for (var d = 0; d < 2; d++)
        {
            Assert.Equal(0, successes.Predictions[0, d, 0]);
            Assert.Equal(0, successes.Values[0, d, 0, 0]);
            Assert.Equal(17 * probability.BaseValues[0, d, 1], successes.BaseValues[0, d, 1], 1e-14);
            Assert.Equal(17 * probability.Values[0, d, 1, 0], successes.Values[0, d, 1, 0], 1e-14);
        }

        Assert.Throws<ArgumentException>(() => PosteriorShap.ExactFromCoefficients(spec, Coefficients(),
            Rows(0), Rows(2), PredictionScale.ExpectedSuccesses, cancellationToken: Token));
    }

    [Fact]
    public void ExpectedSuccessesCanBeRepresentableWhenTheProbabilityRoundsToZero()
    {
        var x = Series.Create([0d, 1, 2], name: "x");
        var hits = Series.Create([1, 2, 3], name: "hits");
        var spec = Binomial(hits, 10).On(Intercept + x, offset: Offset.Fixed([1d, 0, 3]));
        var beta = Tensor.Create<double>([-740, 1], [1, 1, 2]);
        var result = PosteriorShap.ExactFromCoefficients(spec, beta, Rows(-1), Rows(0),
            PredictionScale.ExpectedSuccesses, offsets: [-10], trials: [1 << 30], cancellationToken: Token);

        // The denominator rounds to one. Combine the trial count and the odds on the log scale.
        var expected = Math.Exp(-750 + 30 * Math.Log(2));
        Assert.Equal(expected, result.Predictions[0, 0, 0], double.Epsilon);
        Assert.Equal(1, result.SummarizeContribution(0, 0).ProbabilityPositive);
    }

    [Fact]
    public void InvalidDrawsAndMeasurementRulesFailBeforeReturningAnExplanation()
    {
        var spec = GaussianSpec();
        var beta = Coefficients();
        PosteriorShapResult Explain(Tensor<double>? weights = null) =>
            PosteriorShap.ExactFromCoefficients(spec, beta, Rows(0), Rows(1), PredictionScale.Mean,
                weights, offsets: [1], cancellationToken: Token);

        Assert.Throws<ArgumentException>(() => Explain(Tensor.Create<double>([1, 2], [2, 1])));
        Assert.Throws<ArgumentException>(() => Explain(Tensor.Create<double>([0, 0], [1, 2])));
        Assert.Throws<ArgumentException>(() => Explain(Tensor.Create<double>([-1, 1], [1, 2])));
        Assert.Throws<ArgumentException>(() => Explain(Tensor.Create<double>([1, double.NaN], [1, 2])));
        var large = Explain(Tensor.Create<double>([double.MaxValue, double.MaxValue], [1, 2]));
        Assert.Equal(0.5, large.Weights[0, 0]);
        Assert.Throws<ArgumentException>(() => PosteriorShap.ExactFromCoefficients(spec, beta,
            Rows(0), Rows(1), PredictionScale.Mean, cancellationToken: Token));
        Assert.Throws<ArgumentException>("scale", () => PosteriorShap.ExactFromCoefficients(spec, beta,
            Rows(0), Rows(1), PredictionScale.Probability, offsets: [1], cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => PosteriorShap.ExactFromCoefficients(spec,
            Tensor.Create<double>([1], [1, 1, 1]), Rows(0), Rows(1), PredictionScale.Mean, offsets: [1],
            cancellationToken: Token));
        beta[0, 1, 0] = double.NaN;
        Assert.Throws<ArgumentException>(() => Explain());
    }

    [Fact]
    public void LimitsIncludeAllDrawsAndVaryingEffectsAreRejected()
    {
        var spec = GaussianSpec();
        var beta = Coefficients();
        var groups = GroupIndex.Create(Series.Create(["A", "A", "B"], name: "site"), ["A", "B"]);
        var varying = spec.WithVarying(groups, spec.Design);
        Assert.Throws<NotSupportedException>(() => PosteriorShap.ExactFromCoefficients(varying, beta, Rows(0), Rows(1),
            PredictionScale.Mean, offsets: [1], cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() => PosteriorShap.ExactFromCoefficients(spec, beta, Rows(0, 1), Rows(2),
            PredictionScale.Mean, offsets: [1], limits: new ShapLimits { MaxEvaluations = 5 }, cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() => PosteriorShap.ExactFromCoefficients(spec, beta, Rows(0, 1), Rows(2),
            PredictionScale.Mean, offsets: [1], limits: new ShapLimits { MaxBytes = 1 }, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => PosteriorShap.ExactFromCoefficients(spec, beta, Rows(0), Rows(1),
            PredictionScale.Mean, offsets: [1], cancellationToken: new CancellationToken(true)));
    }
}
