// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Count models with many rows that share a linear predictor, so their rounding errors add up.</summary>
/// <remarks>Each group starts with ones and ends with zeros. The estimates follow from the proportions.</remarks>
public sealed class ManyRowTests
{
    [Theory]
    [InlineData(50_000, new[] { 10_500 })]
    [InlineData(50_000, new[] { 28_500 })]
    [InlineData(50_000, new[] { 37_500 })]
    [InlineData(25_000, new[] { 6_250, 17_250 })]
    [InlineData(25_000, new[] { 22_250, 21_750 })]
    [InlineData(25_000, new[] { 3_750, 21_500 })]
    public void LogisticModelsMatchTheLogitsOfTheProportions(int rows, int[] ones)
    {
        ArgumentNullException.ThrowIfNull(ones);
        var fit = GeneralizedLinearModel.FitBinomial(Create(rows, ones, isPoisson: false)).GetFitOrThrow();
        var deviance = 0.0;
        foreach (var count in ones)
        {
            double zeros = rows - count;
            deviance -= 2 * (count * Math.Log(count / (double)rows) + zeros * Math.Log(zeros / rows));
        }

        Check(fit, deviance, -deviance / 2, [.. ones.Select(count => Math.Log(count / (double)(rows - count)))]);
    }

    [Theory]
    [InlineData(25_000, new[] { 12_750, 18_500 })]
    [InlineData(25_000, new[] { 9_750, 2_750 })]
    [InlineData(50_000, new[] { 8_000, 32_500 })]
    public void PoissonModelsMatchTheLogsOfTheMeans(int rows, int[] ones)
    {
        ArgumentNullException.ThrowIfNull(ones);
        var fit = GeneralizedLinearModel.FitPoisson(Create(rows, ones, isPoisson: true)).GetFitOrThrow();
        var deviance = -2 * ones.Sum(count => count * Math.Log(count / (double)rows));
        Check(fit, deviance, -deviance / 2 - ones.Sum(), [.. ones.Select(count => Math.Log(count / (double)rows))]);
    }

    private static RegressionSpec Create(int rows, int[] ones, bool isPoisson)
    {
        var y = new int[rows * ones.Length];
        var groups = new double[y.Length];
        for (var i = 0; i < ones.Length; i++)
        {
            Array.Fill(y, 1, i * rows, ones[i]);
            Array.Fill(groups, i, i * rows, rows);
        }

        var design = new DesignMatrixBuilder(y.Length).Intercept();
        design = ones.Length > 1 ? design.Continuous("group", groups) : design;
        return isPoisson
            ? new RegressionSpec(design.Build(), Response.Poisson(y), Link.Log)
            : new RegressionSpec(design.Build(), Response.Binomial(y, 1), Link.Logit);
    }

    // The coefficients are the first group and the difference of the second from it.
    private static void Check(CountFit fit, double deviance, double logLikelihood, double[] predictors)
    {
        Assert.Equal(predictors[0], fit.Coefficients[0], 1e-14);
        if (predictors.Length > 1)
        {
            Assert.Equal(predictors[1] - predictors[0], fit.Coefficients[1], 1e-14);
        }

        Assert.Equal(1, fit.Deviance / deviance, 1e-14);
        Assert.Equal(1, fit.LogLikelihood / logLikelihood, 1e-14);
        Assert.InRange(fit.Iterations, 1, 10);
    }
}
