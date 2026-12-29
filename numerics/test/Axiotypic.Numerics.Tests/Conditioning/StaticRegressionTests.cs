// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.Conditioning;

// Fit a line to three points in "General state-space models" of docs/bayesian-compendium-plan.md. The intercept and the
// slope have independent priors with mean zero and variance 10,000. The errors are independent with variance 3.
public sealed class StaticRegressionTests
{
    private const double PriorVariance = 10_000;
    private const double ErrorVariance = 3;
    private static readonly double[] s_x = [10, 20, 30];
    private static readonly double[] s_y = [6.09, 8.81, 10.66];
    private static readonly double[] s_prior = [PriorVariance, 0, 0, PriorVariance];
    private static readonly double[] s_design = [1, 10, 1, 20, 1, 30];
    private static readonly double[] s_error = [ErrorVariance, 0, 0, 0, ErrorVariance, 0, 0, 0, ErrorVariance];

    // XᵀX/3 + I/10,000 = [[1.0001, 20], [20, 1400/3 + 0.0001]] is the posterior precision. The determinant of
    // the covariance of y is 9 times this divisor.
    private const double Divisor = 20_014_030_003;

    private static ReadOnlyTensorSpan<double> View(double[] values, int rows = 1) => new(values, [rows, values.Length / rows]);

    private static GaussianConditioningResult Fit() => GaussianConditioning.Linear([0, 0], View(s_prior, 2),
        View(s_design, 3), [0, 0, 0], View(s_error, 3), s_y);

    private static void CheckMatrix(in ReadOnlyTensorSpan<double> expected, in ReadOnlyTensorSpan<double> actual,
        double tolerance)
    {
        for (var i = 0; i < 2; i++)
        {
            for (var j = 0; j < 2; j++)
            {
                Assert.Equal(expected[i, j], actual[i, j], tolerance);
            }
        }
    }

    [Fact]
    public void ThePosteriorMatchesExactFractions()
    {
        var fit = Fit();
        Assert.True(fit.Succeeded);
        Assert.Equal(3.947243788, fit.Mean[0], 1e-8);
        Assert.Equal(0.2286180744, fit.Mean[1], 1e-8);

        Assert.Equal(79_000_255_600 / Divisor, fit.Mean[0], 1e-12);
        Assert.Equal(4_575_569_000 / Divisor, fit.Mean[1], 1e-12);
        CheckMatrix(View([140_000_030_000 / Divisor, -6_000_000_000 / Divisor,
            -6_000_000_000 / Divisor, 300_030_000 / Divisor], 2), fit.Covariance, 1e-12);

        // The quadratic form is |y − Xm|²/3 + |m|²/10,000.
        var squares = 0.0;
        for (var i = 0; i < 3; i++)
        {
            var residual = s_y[i] - (79_000_255_600 + 4_575_569_000 * s_x[i]) / Divisor;
            squares += residual * residual / ErrorVariance;
        }

        squares += (Math.Pow(79_000_255_600 / Divisor, 2) + Math.Pow(4_575_569_000 / Divisor, 2)) / PriorVariance;
        Assert.Equal(-0.5 * (3 * Math.Log(2 * Math.PI) + Math.Log(9 * Divisor) + squares), fit.LogDensity, 1e-12);

        var before = GaussianConditioning.LinearCovariance(View(s_prior, 2), View(s_design, 3), View(s_error, 3));
        CheckMatrix(before.Covariance, fit.Covariance, 0);
    }

    [Fact]
    public void ThePrecisionEquationsGiveTheSamePosteriorAndDensity()
    {
        var sum = s_x.Sum();
        var squares = s_x.Sum(x => x * x);
        var precision = CholeskyFactorization.Create(View([
            3 / ErrorVariance + 1 / PriorVariance, sum / ErrorVariance,
            sum / ErrorVariance, squares / ErrorVariance + 1 / PriorVariance], 2));
        double[] shift = [s_y.Sum() / ErrorVariance, s_x.Zip(s_y, (x, y) => x * y).Sum() / ErrorVariance];
        var mean = precision.Solve(shift);

        var fit = Fit();
        Assert.Equal(mean[0], fit.Mean[0], 1e-10);
        Assert.Equal(mean[1], fit.Mean[1], 1e-10);
        CheckMatrix(precision.GetInverse().AsReadOnlyTensorSpan(), fit.Covariance, 1e-10);

        // log det S = log det R + log det P + log det of the posterior precision.
        var logDeterminant = 3 * Math.Log(ErrorVariance) + 2 * Math.Log(PriorVariance) + precision.LogDeterminant();
        var quadratic = s_x.Zip(s_y, (x, y) => Math.Pow(y - mean[0] - mean[1] * x, 2)).Sum() / ErrorVariance
            + mean.Sum(value => value * value) / PriorVariance;
        Assert.Equal(-0.5 * (3 * Math.Log(2 * Math.PI) + logDeterminant + quadratic), fit.LogDensity, 1e-10);
    }

    [Fact]
    public void TheJointCovarianceOfTheLineAndThePointsGivesTheSamePosterior()
    {
        // Each entry is an integer, so neither block rounds.
        var cross = new double[6];
        var marginal = new double[9];
        for (var i = 0; i < 3; i++)
        {
            cross[i] = PriorVariance;
            cross[3 + i] = PriorVariance * s_x[i];
            for (var j = 0; j < 3; j++)
            {
                marginal[i * 3 + j] = PriorVariance * (1 + s_x[i] * s_x[j]) + s_error[i * 3 + j];
            }
        }

        var fit = Fit();
        var joint = GaussianConditioning.Joint([0, 0], View(s_prior, 2), View(cross, 2), [0, 0, 0], View(marginal, 3), s_y);
        Assert.Equal<double>(fit.Residual, joint.Residual);
        Assert.Equal(fit.Mean[0], joint.Mean[0], 1e-12);
        Assert.Equal(fit.Mean[1], joint.Mean[1], 1e-12);
        CheckMatrix(fit.Covariance, joint.Covariance, 1e-12);
        Assert.Equal(fit.LogDensity, joint.LogDensity, 1e-12);
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(2, 0, 1)]
    public void OnePointAtATimeGivesTheSamePosteriorInAnyOrder(int first, int second, int third)
    {
        ReadOnlySpan<double> mean = [0, 0];
        var covariance = View(s_prior, 2);
        var logDensity = 0.0;
        foreach (var i in new[] { first, second, third })
        {
            var step = GaussianConditioning.Linear(mean, covariance, View([1, s_x[i]]), [0], View([ErrorVariance]), [s_y[i]]);
            mean = step.Mean;
            covariance = step.Covariance;
            logDensity += step.LogDensity;
        }

        // Each step rounds its result, starting from variances of 10,000.
        var fit = Fit();
        Assert.Equal(fit.Mean[0], mean[0], 1e-10);
        Assert.Equal(fit.Mean[1], mean[1], 1e-10);
        CheckMatrix(fit.Covariance, covariance, 1e-10);
        Assert.Equal(fit.LogDensity, logDensity, 1e-10);
    }

    [Fact]
    public void LeastSquaresHasNoPriorSoItsLineDiffers()
    {
        var line = LeastSquares.Create(View(s_design, 3)).Solve(s_y);
        Assert.Equal(3.95, line.Coefficients[0], 1e-12);
        Assert.Equal(0.2285, line.Coefficients[1], 1e-12);

        // The prior pulls the intercept toward zero.
        var fit = Fit();
        Assert.InRange(line.Coefficients[0] - fit.Mean[0], 0.002, 0.003);
        Assert.InRange(fit.Mean[1] - line.Coefficients[1], 0.0001, 0.0002);
    }
}
