// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks the errors of the group modes against formulas. The tests of each kind of fit compare them with lme4.</summary>
public sealed class ModeErrorTests
{
    // The values of x in each group. Three rows at zero say nothing about a slope, and one row or two equal ones cannot
    // separate it from an intercept.
    private static readonly double[][] s_rows =
        [[0, 0, 0], [2], [1, 1], [-2, -1, 0, 1, 2], [-1, 0, 3], [0, 1], [-2, 2, 2, 1], [-3, -1, 1, 2, 4, 5], [1, 2, 3]];

    [Theory]
    [InlineData(1, 1, Covariance.Unstructured, 1e-10)]
    [InlineData(1, 1, Covariance.Diagonal, 1e-10)]
    [InlineData(1, 1e-140, Covariance.Unstructured, 1e-10)]
    [InlineData(1, 1e140, Covariance.Unstructured, 1e-10)]
    [InlineData(1e5, 1, Covariance.Unstructured, 1e-4)]
    [InlineData(1e5, 1, Covariance.Diagonal, 1e-4)]
    public void AnInterceptAndASlopeMatchTheNormalFormula(double effects, double unit, Covariance structure, double tolerance)
    {
        // Rounding grows with the square of the effects over the residuals, where the rows of a group leave a deviation open.
        int[] keys = [.. s_rows.SelectMany((rows, g) => rows.Select(_ => g))];
        double[] x = [.. s_rows.SelectMany(rows => rows)];
        double[] y = [.. keys.Select((g, i) => unit * (effects * (Math.Sin(2.3 * g) + (0.7 * Math.Cos(1.9 * g) * x[i]) + (0.4 * Math.Sin(2.3 * g) * x[i]))
            + Math.Sin(12.9898 * i)))];
        var line = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var groups = GroupIndex.Create(Series.Create(keys, name: "group"), [.. Enumerable.Range(0, s_rows.Length + 1)]);
        var spec = new RegressionSpec(line, Response.Gaussian(y), Link.Identity).WithVarying(groups, line, structure);
        foreach (var factorization in new[] { MixedModelFactorization.Dense, MixedModelFactorization.Sparse })
        {
            var fit = GeneralizedLinearMixedModel.Fit(spec, factorization: factorization).GetFitOrThrow();
            Assert.False(fit.IsSingular);
            var block = fit.Varying[0];
            var (a, b, c) = (block.Covariance[0, 0] / fit.Dispersion, block.Covariance[0, 1] / fit.Dispersion, block.Covariance[1, 1] / fit.Dispersion);
            for (var g = 0; g <= s_rows.Length; g++)
            {
                // The covariance (S^-1 + Z'Z)^-1 of the two deviations, in units of the residual variance.
                var rows = g < s_rows.Length ? s_rows[g] : [];
                var (count, sum, squares) = (rows.Length, rows.Sum(), rows.Sum(value => value * value));
                var determinant = (a * c) - (b * b);
                var scale = 1 + (a * count) + (2 * b * sum) + (c * squares) + (((count * squares) - (sum * sum)) * determinant);
                Assert.Equal(1, block.ModeErrors[g, 0] / Math.Sqrt(fit.Dispersion * (a + (squares * determinant)) / scale), tolerance);
                Assert.Equal(1, block.ModeErrors[g, 1] / Math.Sqrt(fit.Dispersion * (c + (count * determinant)) / scale), tolerance);
            }
        }
    }

    [Fact]
    public void AGroupWithoutRowsKeepsItsErrorWhereTheVarianceRoundsToZero()
    {
        // The school means are 1, 3, 5 and 7, so the variances are 1 within schools and 20/3 - 1/3 between them. The units of
        // the scores and of the one varying column put the standard deviation near 1e-164, whose square is below every double.
        double[] y = [.. Enumerable.Range(0, 12).Select(i => 1e-64 * ((2 * (i / 3)) + (i % 3)))];
        var groups = GroupIndex.Create(Series.Create([.. Enumerable.Range(0, 12).Select(i => i / 3)], name: "school"), [0, 1, 2, 3, 4]);
        var column = new DesignMatrixBuilder().Continuous("x", [.. y.Select(_ => 1e100)]).Build();
        var spec = new RegressionSpec(new DesignMatrixBuilder(y.Length).Intercept().Build(), Response.Gaussian(y), Link.Identity)
            .WithVarying(groups, column);
        foreach (var factorization in new[] { MixedModelFactorization.Dense, MixedModelFactorization.Sparse })
        {
            var fit = GeneralizedLinearMixedModel.Fit(spec, factorization: factorization).GetFitOrThrow();
            Assert.False(fit.IsSingular);
            var block = fit.Varying[0];
            Assert.Equal(0, block.Covariance[0, 0]);
            for (var g = 0; g < 4; g++)
            {
                Assert.Equal(1, block.ModeErrors[g, 0] / (Math.Sqrt(19.0 / 60) * 1e-164), 1e-6);
            }

            Assert.Equal(1, block.ModeErrors[4, 0] / (Math.Sqrt(19.0 / 3) * 1e-164), 1e-6);
        }
    }

    [Fact]
    public void ThePersonsOfAFourItemTestHaveTheReferenceErrors()
    {
        // The table of answer patterns under "Reference values" in docs/item-response-plan.md. Each row counts the people with
        // the pattern, whose first digit is the answer to item 1.
        int[] people = [138, 19, 16, 7, 52, 15, 28, 16, 141, 28, 47, 29, 149, 58, 127, 130];
        Assert.Equal(1000, people.Sum());
        int[] patterns = [.. people.SelectMany((count, pattern) => Enumerable.Repeat(pattern, count))];
        int[] person = [.. patterns.SelectMany((_, i) => Enumerable.Repeat(i, 4))];
        int[] answers = [.. patterns.SelectMany(pattern => Enumerable.Range(0, 4).Select(item => (pattern >> (3 - item)) & 1))];
        var items = new DesignMatrixBuilder();
        for (var item = 0; item < 4; item++)
        {
            items.Continuous("item" + (item + 1), [.. answers.Select((_, i) => i % 4 == item ? 1d : 0)]);
        }

        var groups = GroupIndex.Create(Series.Create(person, name: "person"), [.. Enumerable.Range(0, 1000)]);
        var spec = new RegressionSpec(items.Build(), Response.Binomial(answers, 1), Link.Logit)
            .WithVarying(groups, new DesignMatrixBuilder(answers.Length).Intercept().Build());
        var fit = GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 25).GetFitOrThrow();
        Assert.Equal(-2437.84658286, fit.LogLikelihood, 1e-6);
        var ability = fit.Varying[0];
        Assert.Equal(1.34455639, Math.Sqrt(ability.Covariance[0, 0]), 1e-5);

        var first = Array.IndexOf(patterns, 0b1100);
        Assert.Equal(0.01485, ability.Modes[first, 0], 2e-5);
        Assert.Equal(0.84813, ability.ModeErrors[first, 0], 2e-5);
        for (var i = 0; i < 1000; i++)
        {
            // The curvature at the mode is that of the prior plus p (1 - p) for each answer.
            var information = Enumerable.Range(4 * i, 4).Sum(row => fit.FittedValues[row] * (1 - fit.FittedValues[row]));
            Assert.Equal(1 / Math.Sqrt((1 / ability.Covariance[0, 0]) + information), ability.ModeErrors[i, 0], 1e-10);
        }
    }
}
