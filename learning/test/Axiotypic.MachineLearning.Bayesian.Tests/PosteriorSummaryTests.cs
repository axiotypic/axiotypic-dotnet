// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.MachineLearning.Bayesian;

public sealed class PosteriorSummaryTests
{
    private static PosteriorShapResult Intercepts(double[] values, double[]? weights = null)
    {
        var spec = Gaussian(Series.Create([1d, 2], name: "y")).On(Intercept);
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([0d], name: "unused")];
        return PosteriorShap.ExactFromCoefficients(spec, Tensor.Create(values, [1, values.Length, 1]),
            rows, rows, FormulaShapOutput.Mean, weights is null ? null : Tensor.Create(weights, [1, weights.Length]),
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void OppositePredictionsRetainTheirSmallMean()
    {
        // Consecutive doubles here differ by two. Dividing by the largest magnitude changes that difference.
        var result = Intercepts([1e16, -9_999_999_999_999_998d]);
        Assert.Equal(1, result.SummarizePrediction(0).Mean);
        Assert.Equal(1, result.SummarizeBaseValue(0).Mean);
        var thirds = Intercepts([1e16, -9_999_999_999_999_998d, 0]);
        Assert.Equal(2.0 / 3, thirds.SummarizePrediction(0).Mean);
    }

    [Fact]
    public void CancelingExtremesLeaveTheSmallDrawInTheMean()
    {
        var result = Intercepts([-double.MaxValue, 3e-18, double.MaxValue]);
        Assert.Equal(1e-18, result.SummarizePrediction(0).Mean, 1e-33);
        var smallest = Intercepts([-double.MaxValue, double.Epsilon, double.MaxValue], [1, 4, 1]);
        Assert.Equal(double.Epsilon, smallest.SummarizePrediction(0).Mean);
    }

    [Fact]
    public void RoundedProductsCancelBeforeTheMeanIsRounded()
    {
        // In fifths, the rounded products for 1 + 2 - 3 leave a residual much larger than the fourth draw.
        var result = Intercepts([1, 2, -3, 5e-40, 0]);
        Assert.Equal(1e-40, result.SummarizePrediction(0).Mean, 1e-55);
    }

    [Fact]
    public void MeanStaysWithinTheSupportAtBothEndsOfTheDoubleRange()
    {
        Assert.Equal(double.Epsilon, Intercepts([0, 2 * double.Epsilon]).SummarizePrediction(0).Mean);
        var large = Intercepts([double.MaxValue, Math.BitDecrement(double.MaxValue), double.MaxValue]);
        Assert.InRange(large.SummarizePrediction(0).Mean, Math.BitDecrement(double.MaxValue), double.MaxValue);
    }

    [Fact]
    public void UpperProbabilityRoundedToOneIncludesTheLastPositiveWeight()
    {
        var tail = Math.ScaleB(1, -53);
        var result = Intercepts([2, 1, 0, 3], [tail, 0.5 - tail, 0.5, 0]);
        var summary = result.SummarizePrediction(0, Math.BitDecrement(1));
        Assert.Equal(0, summary.Lower);
        Assert.Equal(2, summary.Upper);
        Assert.Equal(0.5, summary.ProbabilityPositive);
    }

    [Fact]
    public void OnlyAnOriginallyZeroWeightCanExcuseAMissingCoefficient()
    {
        Assert.Throws<ArgumentException>("coefficients",
            () => Intercepts([1, double.NaN], [double.MaxValue, double.Epsilon]));
        var result = Intercepts([1, double.NaN], [double.MaxValue, 0]);
        Assert.True(double.IsNaN(result.Predictions[0, 1, 0]));
        Assert.Equal(1, result.SummarizePrediction(0).Mean);
    }
}
