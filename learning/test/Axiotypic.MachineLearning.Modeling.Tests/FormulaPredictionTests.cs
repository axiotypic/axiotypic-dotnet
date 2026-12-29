// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FormulaPredictionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Rows(params double[] x) => [ReadOnlySeries.Create(x, name: "x")];

    [Fact]
    public void GaussianOffsetsShiftEachBaseAndPredictionByTheSameAmount()
    {
        var x = Series.Create([1d, 2, 3, 4], name: "x");
        var y = Series.Create([2d, 3, 6, 9], name: "y");
        var spec = Gaussian(y).On(Intercept + Continuous(x, Center.Mean, Scale.SampleStandardDeviation),
            offset: Offset.Fixed([1d, -1, 2, 3]));
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var reference = Rows(1, 2);
        var queries = Rows(4, 4);
        double[] offsets = [-1, 7];
        var result = FormulaShap.Exact(fit, reference, queries, FormulaShapOutput.Mean,
            offsets: offsets, cancellationToken: Token);
        var predicted = fit.PredictMean(fit.Schema.Transform(queries), Offset.Fixed(offsets));
        for (var i = 0; i < offsets.Length; i++)
        {
            var sameOffset = Offset.Fixed([offsets[i], offsets[i]]);
            var baseline = fit.PredictMean(fit.Schema.Transform(reference), sameOffset).Average();
            Assert.Equal(baseline, result.BaseValues[i], 1e-12);
            Assert.Equal(predicted[i], result.Predictions[i], 1e-12);
            Assert.Equal(predicted[i] - baseline, result.Values[i, 0], 1e-12);
        }

        Assert.Equal(8, result.BaseValues[1] - result.BaseValues[0], 1e-12);
        Assert.Equal(result.Values[0, 0], result.Values[1, 0], 1e-12);
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, queries,
            FormulaShapOutput.Mean, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, queries,
            FormulaShapOutput.Mean, offsets: [1], cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, queries,
            FormulaShapOutput.Mean, offsets: [1, double.NaN], cancellationToken: Token));
    }

    [Fact]
    public void PoissonExposureScalesCountsAndTheirContributionsButLeavesRatesAlone()
    {
        var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
        var y = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "y");
        var spec = Poisson(y).On(Intercept + x, offset: Offset.LogExposure([1d, 2, 1, 1, 1, 2, 2, 1]));
        var fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
        var reference = Rows(-1, 0);
        var queries = Rows(2, 2);
        double[] exposure = [0.5, 4];
        var counts = FormulaShap.Exact(fit, reference, queries, FormulaShapOutput.ExpectedCount,
            exposure: exposure, cancellationToken: Token);
        var rates = FormulaShap.Exact(fit, reference, queries, FormulaShapOutput.Rate,
            exposure: exposure, limits: new ShapLimits { MaxEvaluations = 4 }, cancellationToken: Token);
        var logs = FormulaShap.Exact(fit, reference, queries, FormulaShapOutput.LinearPredictor,
            exposure: exposure, cancellationToken: Token);
        var predicted = fit.PredictMean(fit.Schema.Transform(queries), Offset.LogExposure(exposure));
        for (var i = 0; i < exposure.Length; i++)
        {
            var sameExposure = Offset.LogExposure([exposure[i], exposure[i]]);
            var baseline = fit.PredictMean(fit.Schema.Transform(reference), sameExposure).Average();
            Assert.Equal(predicted[i], counts.Predictions[i], 1e-12);
            Assert.Equal(baseline, counts.BaseValues[i], 1e-12);
            Assert.Equal(predicted[i] - baseline, counts.Values[i, 0], 1e-12);
            Assert.Equal(predicted[i] / exposure[i], rates.Predictions[i], 1e-12);
            Assert.Equal(baseline / exposure[i], rates.BaseValues[i], 1e-12);
            Assert.Equal(counts.Values[i, 0] / exposure[i], rates.Values[i, 0], 1e-12);
            Assert.Equal(Math.Log(predicted[i]), logs.Predictions[i], 1e-12);
        }

        Assert.Equal(rates.BaseValues[0], rates.BaseValues[1]);
        // Both rates use the same two unit-exposure reference rows. Counts need a pass per exposure.
        Assert.Equal(4, rates.EvaluationCount);
        Assert.Equal(3, rates.BatchCount);
        Assert.Equal(6, counts.EvaluationCount);
        Assert.Equal(logs.Values[0, 0], logs.Values[1, 0], 1e-12);
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, queries,
            FormulaShapOutput.ExpectedCount, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, queries,
            FormulaShapOutput.ExpectedCount, offsets: exposure, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, queries,
            FormulaShapOutput.Rate, exposure: [1, 0], cancellationToken: Token));
    }

    [Fact]
    public void OriginalCategoryKeysRemainDistinctBeyondDoublePrecision()
    {
        const long a = 1L << 53;
        const long b = a + 1;
        var id = Series.Create([a, a, b, b], name: "id");
        var y = Series.Create([1d, 3, 6, 8], name: "y");
        var spec = Gaussian(y).On(Intercept + Categorical(id, Coding.Treatment(a), [a, b]));
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        ReadOnlyDataFrame reference = [ReadOnlySeries.Create([a], name: "id")];
        ReadOnlyDataFrame query = [ReadOnlySeries.Create([b], name: "id")];
        var result = FormulaShap.Exact(fit, reference, query, FormulaShapOutput.Mean, cancellationToken: Token);
        Assert.Equal(2, result.BaseValues[0], 1e-12);
        Assert.Equal(5, result.Values[0, 0], 1e-12);
        Assert.Equal(7, result.Predictions[0], 1e-12);
    }

    [Fact]
    public void InterceptOnlyPredictionsHaveNoContributions()
    {
        var y = Series.Create([1d, 3, 5], name: "y");
        var fit = GeneralizedLinearModel.FitGaussian(Gaussian(y).On(Intercept)).GetFitOrThrow();
        var result = FormulaShap.Exact(fit, Rows(1, 2, 3), Rows(4, 5), FormulaShapOutput.Mean, cancellationToken: Token);
        Assert.True(result.InputNames.IsEmpty);
        Assert.True(result.GetValues(1).IsEmpty);
        Assert.Equal(3, result.BaseValues[1], 1e-12);
        Assert.Equal(result.BaseValues[1], result.Predictions[1]);
    }
}
