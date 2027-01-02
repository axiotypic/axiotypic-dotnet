// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;
using static Axiotypic.Statistics.Categorical.Tests.ResponseFitTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class RetrospectiveFitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AnEmptyProfileHasZeroMassEvenIfItsLogitOverflows()
    {
        var spec = Example([[2, 1], [1, 2], [0, 0]], [0, 1, double.MaxValue]);
        var fit = RetrospectiveLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        // Each class has three observations. The two observed profiles fit exactly.
        var probabilities = fit.ProfileProbabilities();
        AllNear([2.0 / 3, 1.0 / 3, 1.0 / 3, 2.0 / 3], probabilities.AsSpan(0, 4));
        Assert.Equal(0, probabilities[4]);
        Assert.Equal(0, probabilities[5]);
        Assert.Throws<OverflowException>(() => fit.Partial.Predict(spec.Design));
    }

    [Fact]
    public void C18FixedDensityRatiosHaveExactlyZeroJointCovariance()
    {
        foreach (var spec in new[] { Example([[2, 2, 3], [2, 2, 3]]), Example([[2, 3], [2, 4]]) })
        {
            var fit = RetrospectiveLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
            for (var c = 1; c < spec.Classes.LevelCount; c++)
            {
                var contrast = fit.PopulationContrast(spec.Design, c, 0);
                for (var i = 0; i < 2; i++)
                {
                    Assert.Equal(0, contrast.Values[i]);
                    Assert.Equal(0, contrast[i].StandardError);
                    Assert.True(double.IsNaN(contrast[i].PValue));
                    for (var j = 0; j < 2; j++)
                        Assert.Equal(0, contrast.Covariance[i, j]);
                }
            }
        }

        // At equal class proportions the slope still varies, but its contribution
        // vanishes at the mean profile. Only the two outer rows have uncertainty.
        var centered = Example([[2, 2, 3], [2, 2, 3]], [-1, 1]);
        var model = RetrospectiveLogit.Fit(centered, cancellationToken: Token).GetFitOrThrow();
        var ratios = model.PopulationContrast(At(centered, -1, 0, 1), 1, 0);
        Assert.Equal(0, ratios[1].StandardError);
        Assert.True(double.IsNaN(ratios[1].PValue));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(0, ratios.Covariance[i, 1]);
            Assert.Equal(0, ratios.Covariance[1, i]);
        }
        Near(0.5, ratios.Covariance[0, 0]);
        Near(-0.5, ratios.Covariance[0, 2]);
    }

    [Fact]
    public void C18TheExtendedModelAgreesWithIndependentPoissonProfileEffects()
    {
        // Twenty-one distinct points in two dimensions, each observed in just one population.
        int[] labels = [1, 0, 2, 1, 1, 0, 2, 0, 1, 1, 2, 1, 0, 1, 0, 2, 1, 1, 0, 1, 2];
        var x = Enumerable.Range(1, 21).Select(i => Math.Log(1 + i / 5.0)).ToArray();
        var y = Enumerable.Range(1, 21).Select(i => Math.Log(1 + i * 7 % 19 / 10.0)).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Continuous<double>("y", y).Build();
        var response = Response.Multinomial([.. labels.Select(c => new[] { c == 0 ? 1 : 0, c == 1 ? 1 : 0, c == 2 ? 1 : 0 })]);
        var spec = CategoricalResponseSpec.Create(IpfTests.Axis("population", 3), response, design);
        var fit = RetrospectiveLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        Assert.Equal([6L, 10L, 5L], fit.ClassTotals.ToArray());
        Assert.Equal(36, fit.Partial.DegreesOfFreedom);
        var poisson = Poisson(spec);
        Near(poisson.Deviance, fit.Deviance);

        var densities = fit.ProfileProbabilities();
        var extended = LogFactorial(6) + LogFactorial(10) + LogFactorial(5);
        for (var i = 0; i < 21; i++)
        {
            extended += Math.Log(densities[3 * i + labels[i]]);
            for (var c = 0; c < 3; c++)
                Near(poisson.FittedValues[3 * i + c] / fit.ClassTotals[c], densities[3 * i + c]);
        }
        Near(extended, fit.ExtendedLogLikelihood);
        for (var c = 0; c < 3; c++)
            Near(1, Enumerable.Range(0, 21).Sum(i => densities[3 * i + c]));

        var next = design.Schema.Transform(DataFrame.Create(Series.Create([Math.Log(4.1), Math.Log(9)], name: "x"),
            Series.Create([Math.Log(1.1), Math.Log(5)], name: "y")));
        var ratios = fit.PopulationContrast(next, 2, 1);
        var equal = fit.Allocate(next, [1, 1, 1]);
        var proportional = fit.Allocate(next, [6, 10, 5]);
        AllNear(fit.Partial.Predict(next), proportional);
        for (var row = 0; row < 2; row++)
        {
            var expected = Math.Log(2);
            for (var j = 0; j < 3; j++)
                expected += next[row, j] * (poisson.Coefficients[24 + j] - poisson.Coefficients[21 + j]);
            Near(expected, ratios.Values[row]);
            Near(expected, Math.Log(equal[3 * row + 2] / equal[3 * row + 1]));
            for (var other = 0; other < 2; other++)
            {
                var covariance = -1.0 / 5 - 1.0 / 10;
                for (var j = 0; j < 3; j++)
                    for (var h = 0; h < 3; h++)
                        covariance += next[row, j] * next[other, h] *
                            (poisson.Covariance[24 + j, 24 + h] + poisson.Covariance[21 + j, 21 + h]
                            - poisson.Covariance[24 + j, 21 + h] - poisson.Covariance[21 + j, 24 + h]);
                Near(covariance, ratios.Covariance[row, other]);
            }
        }
        Assert.Throws<InvalidOperationException>(() => fit.PopulationIntercept(1));
        Assert.Throws<ArgumentException>(() => fit.Allocate(next, [0, 0, 0]));
    }

    [Fact]
    public void C18ThreeKnownSamplingFractionsCalibrateOnlyTheIntercepts()
    {
        // Two profiles and two coefficients per class reproduce the observed odds. Dividing each count by the sampling
        // fraction of its class gives the population counts below.
        var spec = Example([[2, 6, 2], [8, 4, 5]], [3, 4]);
        double[] fractions = [1.0 / 16, 1.0 / 12, 1.0 / 20];
        var fit = RetrospectiveLogit.Fit(spec, fractions, Token).GetFitOrThrow();
        var plain = RetrospectiveLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        double[] population = [32, 72, 40, 128, 48, 100];
        Assert.Equal(0, fit.PopulationIntercept(0));
        for (var c = 1; c < 3; c++)
        {
            var first = Math.Log(population[c] / population[0]);
            var second = Math.Log(population[3 + c] / population[3]);
            // Extend the line through the log odds at x = 3 and 4 back to zero.
            Near(4 * first - 3 * second, fit.PopulationIntercept(c));
            Near(second - first, fit.Partial.Coefficients[2 * c - 1]);
            var ratios = fit.PopulationContrast(spec.Design, c, 0);
            AllNear(plain.PopulationContrast(spec.Design, c, 0).Values, ratios.Values);
        }
        AllNear(plain.Partial.Coefficients, fit.Partial.Coefficients);
        AllNear(plain.Allocate(spec.Design, [1, 2, 3]), fit.Allocate(spec.Design, [1, 2, 3]));

        Assert.Throws<ArgumentOutOfRangeException>(() => fit.PopulationIntercept(3));
        Assert.Throws<ArgumentException>(() => RetrospectiveLogit.Fit(spec, [0.5, 0.5], Token));
        foreach (var invalid in new[] { 0, 1.5, double.NaN })
            Assert.Throws<ArgumentOutOfRangeException>(() => RetrospectiveLogit.Fit(spec, [0.5, 0.5, invalid], Token));
    }

    [Fact]
    public void C18PriorsBreakTiesEvenAtExtremeLogits()
    {
        var spec = Example([[2, 1, 1], [1, 4, 4]], [0, 1]);
        var fit = RetrospectiveLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        // The last two classes have identical distributions. At either extreme
        // the prior on class zero excludes it, even when it has the largest logit.
        var rows = At(spec, 1e17, -1e17);
        AllNear([0, 0], fit.PopulationContrast(rows, 1, 2).Values);
        AllNear([0, 0.25, 0.75, 0, 0.25, 0.75], fit.Allocate(rows, [0, 1, 3]));
    }

    [Fact]
    public void C18CalibrationAndExternalPriorsAreSeparateFromTheClassTotals()
    {
        var spec = Example([[2, 6], [8, 4]], [0, 1]);
        var fit = RetrospectiveLogit.Fit(spec, [0.25, 0.5], Token).GetFitOrThrow();
        Near(Math.Log(1.5), fit.PopulationIntercept(1));
        var ratios = fit.PopulationContrast(spec.Design, 1, 0);
        Near(Math.Log(3), ratios.Values[0]);
        Near(1.0 / 2 + 1.0 / 6 - 0.2, ratios.Covariance[0, 0]);
        Near(-0.2, ratios.Covariance[0, 1]);
        AllNear([0.4, 0.6, 0.8, 0.2], fit.Allocate(spec.Design, [2, 1]));
        AllNear([0, 1, 0, 1], fit.Allocate(spec.Design, [0, 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => RetrospectiveLogit.Fit(spec, [0, 1], Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => fit.Allocate(spec.Design, [double.NaN, 1]));
    }

    private static PoissonFit Poisson(CategoricalResponseSpec spec)
    {
        var cells = Enumerable.Range(0, spec.Response.Counts.Length).ToArray();
        var design = new DesignMatrixBuilder();
        for (var row = 0; row < spec.Response.Count; row++)
            design.Continuous<int>($"profile{row}", [.. cells.Select(i => i / 3 == row ? 1 : 0)]);
        for (var c = 1; c < 3; c++)
            for (var j = 0; j < spec.Design.ColumnCount; j++)
                design.Continuous<double>($"class{c}column{j}", [.. cells.Select(i => i % 3 == c ? spec.Design[i / 3, j] : 0)]);
        var data = new RegressionSpec(design.Build(), Response.Poisson(spec.Response.Counts), Link.Log);
        return GeneralizedLinearModel.FitPoisson(data, Token).GetFitOrThrow();
    }
}
