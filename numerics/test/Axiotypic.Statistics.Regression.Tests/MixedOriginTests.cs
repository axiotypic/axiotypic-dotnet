// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Mixed models whose fit must not depend on where a predictor has its zero.</summary>
/// <remarks>
/// A different origin of time changes the intercepts and their covariance with the slopes, but not the model. Far from
/// zero, a search can stop where the group covariance has lost a rank and no variance alone improves the likelihood.
/// </remarks>
public sealed class MixedOriginTests
{
    private const int Streams = 100;
    private static readonly double[] s_origins = [0, 1, 10, 2016];

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    public void ShiftedTimesReachTheExactMaximum(MixedModelMethod method)
    {
        var singular = 0;
        for (var stream = 0; stream < Streams; stream++)
        {
            // The first of five times is the zero of the simulated intercepts, with SD 1. The slopes have SD 0.5.
            var y = Simulate(stream, 20, 5, [1, 0.5], 0);
            var (maximum, rank) = Maximum(y, 20, 5, 2, method);
            singular += rank < 2 ? 1 : 0;
            var centered = Fit(-2);
            foreach (var origin in s_origins)
            {
                var shifted = Fit(origin);
                Assert.Equal(centered.Coefficients[1], shifted.Coefficients[1], 1e-6);
                Assert.Equal(Math.Sqrt(centered.Covariance[1, 1]), Math.Sqrt(shifted.Covariance[1, 1]), 1e-6);
                Assert.Equal(centered.Varying[0].Covariance[1, 1], shifted.Varying[0].Covariance[1, 1], 1e-5);
                Assert.Equal(0, Enumerable.Range(0, y.Length).Max(i => Math.Abs(centered.FittedValues[i] - shifted.FittedValues[i])), 1e-5);
                if (rank == 2)
                {
                    // In a balanced design, the slope is the mean of 20 independent slopes.
                    var expected = method == MixedModelMethod.MaximumLikelihood ? 20 : 19;
                    Assert.Equal(expected, shifted.GetCoefficientTest(1).DegreesOfFreedom, 1e-3);
                }
            }

            MixedModelFit Fit(double origin)
            {
                var fit = GeneralizedLinearMixedModel.Fit(Specification(Response.Gaussian(y), Link.Identity, 20, 5, 2, origin), method).GetFitOrThrow();
                Assert.Equal(maximum, fit.LogLikelihood, 1e-6);
                Assert.Equal(rank < 2, fit.IsSingular);
                return fit;
            }
        }

        // Check fits with a maximum at the boundary too.
        Assert.InRange(singular, 1, Streams - 1);
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    public void ShiftedTimesAndSquaresReachTheExactMaximum(MixedModelMethod method)
    {
        // The simulated curves of the groups are closest to each other five steps before the first time. With stream 320, a
        // search in orthonormal columns still stops up to 1.3 below the maximum, at a singular covariance.
        foreach (var stream in Enumerable.Range(0, 40).Append(248).Append(320))
        {
            var y = Simulate(stream, 12, 6, [0.5, 0.3, 0.09], -5);
            var (maximum, rank) = Maximum(y, 12, 6, 3, method);
            var fits = s_origins.Prepend(-2.5).Select(origin => GeneralizedLinearMixedModel.Fit(
                Specification(Response.Gaussian(y), Link.Identity, 12, 6, 3, origin), method).GetFitOrThrow()).ToArray();
            Assert.All(fits, fit => Assert.Equal(maximum, fit.LogLikelihood, 1e-6));

            // A fit can also be singular at full rank. With stream 37 and REML, the smallest variance of the group effects is
            // 1e-4 times that of the residuals, and a zero lowers the likelihood by only 2e-8.
            Assert.All(fits, fit => Assert.Equal(fits[0].IsSingular, fit.IsSingular));
            Assert.True(rank == 3 || fits[0].IsSingular);
        }
    }

    [Theory]
    [InlineData(Family.Poisson)]
    [InlineData(Family.Binomial)]
    public void ShiftedTimesGiveTheSameCountFit(Family family)
    {
        for (var stream = 0; stream < 15; stream++)
        {
            var random = new Philox(2, (uint)stream);
            var effects = Enumerable.Range(0, 40).Select(j => (j % 2 == 0 ? 0.5 : 0.25) * NormalDistribution.Standard.Sample(random)).ToArray();
            var eta = Enumerable.Range(0, 100).Select(i => 0.5 + effects[i / 5 * 2] + effects[i / 5 * 2 + 1] * (i % 5)).ToArray();
            var (response, link) = family == Family.Poisson
                ? ((Response)Response.Poisson(eta.Select(v => (int)new PoissonDistribution(Math.Exp(v)).Sample(random)).ToArray()), Link.Log)
                : (Response.Binomial(eta.Select(v => Enumerable.Range(0, 8).Count(_ => random.NextDouble() * (1 + Math.Exp(-v)) < 1)).ToArray(), 8), Link.Logit);
            var centered = GeneralizedLinearMixedModel.Fit(Specification(response, link, 20, 5, 2, -2)).GetFitOrThrow();
            foreach (var origin in s_origins)
            {
                var shifted = GeneralizedLinearMixedModel.Fit(Specification(response, link, 20, 5, 2, origin)).GetFitOrThrow();
                Assert.Equal(centered.LogLikelihood, shifted.LogLikelihood, 1e-6);
                Assert.Equal(centered.IsSingular, shifted.IsSingular);
                Assert.Equal(centered.Coefficients[1], shifted.Coefficients[1], 1e-5);
                Assert.Equal(Math.Sqrt(centered.Covariance[1, 1]), Math.Sqrt(shifted.Covariance[1, 1]), 1e-5);
            }
        }
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    public void NestedInterceptsReachTheExactVariance(MixedModelMethod method)
    {
        // Eight groups of three parts of two rows. Only the parts differ. The residuals are a thousandth as large, so a
        // search can pass the maximum of the group variance and end near zero, where its factor has almost no derivative.
        var parts = Enumerable.Range(0, 48).Select(i => i / 2).ToArray();
        var groups = parts.Select(part => part / 3).ToArray();
        var design = new DesignMatrixBuilder(48).Intercept().Build();
        var positive = 0;
        for (var stream = 0; stream < 40; stream++)
        {
            var random = new Philox(1, (uint)stream);
            var effects = Enumerable.Range(0, 24).Select(_ => NormalDistribution.Standard.Sample(random)).ToArray();
            var y = parts.Select(part => effects[part] + 0.001 * NormalDistribution.Standard.Sample(random)).ToArray();
            var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
                .WithVarying(Groups(groups, "group"), design).WithVarying(Groups(parts, "part"), design);

            // Analysis of variance. The mean squares of groups and parts have expectations that differ by six group variances.
            var partMeans = Enumerable.Range(0, 24).Select(part => (y[2 * part] + y[2 * part + 1]) / 2).ToArray();
            var groupMeans = Enumerable.Range(0, 8).Select(group => partMeans.AsSpan(3 * group, 3).ToArray().Average()).ToArray();
            var between = 6 * groupMeans.Sum(mean => Square(mean - groupMeans.Average())) / (method == MixedModelMethod.MaximumLikelihood ? 8 : 7);
            var within = 2 * Enumerable.Range(0, 24).Sum(part => Square(partMeans[part] - groupMeans[part / 3])) / 16;
            var expected = Math.Max(0, (between - within) / 6);
            positive += expected > 0 ? 1 : 0;

            var fit = GeneralizedLinearMixedModel.Fit(spec, method).GetFitOrThrow();
            Assert.Equal(expected, fit.Varying[0].Covariance[0, 0], 1e-3);
        }

        Assert.InRange(positive, 10, 30);
    }

    private static double Square(double value) => value * value;

    internal static GroupIndex<int> Groups(int[] keys, string name) =>
        GroupIndex.Create(Series.Create(keys, name: name), keys.Distinct().ToArray());

    // Polynomials of time with coefficients that vary between groups about zero, and residuals with SD 1.
    internal static double[] Simulate(int stream, int groups, int times, double[] deviations, double pivot)
    {
        var random = new Philox(1, (uint)stream);
        var order = deviations.Length;
        var effects = Enumerable.Range(0, groups * order)
            .Select(j => deviations[j % order] * NormalDistribution.Standard.Sample(random)).ToArray();
        return [.. Enumerable.Range(0, groups * times).Select(i => NormalDistribution.Standard.Sample(random)
            + Enumerable.Range(0, order).Sum(j => effects[i / times * order + j] * Math.Pow(i % times - pivot, j)))];
    }

    // An intercept, the time and perhaps its square, for the population and for each group. The first time is the origin.
    private static RegressionSpec Specification(Response response, Link link, int groups, int times, int order, double origin)
    {
        var time = Enumerable.Range(0, groups * times).Select(i => origin + i % times).ToArray();
        var builder = new DesignMatrixBuilder().Intercept().Continuous("time", time);
        var design = (order == 3 ? builder.Continuous("square", time.Select(Square).ToArray()) : builder).Build();
        return new RegressionSpec(design, response, link)
            .WithVarying(Groups([.. time.Select((_, i) => i / times)], "group"), design, Covariance.Unstructured);
    }

    // Every group has the same times, so the maximum has a closed form. In orthonormal polynomials of time, the scores of
    // the groups are independent of the residuals, and their covariance is the residual variance plus any covariance of the
    // group effects. So the estimate has the eigenvalues of the sample covariance, but none below the residual variance.
    // Those are pooled with the residuals. The rank is the number of the others.
    internal static (double LogLikelihood, int Rank) Maximum(double[] y, int groups, int times, int order, MixedModelMethod method)
    {
        var basis = new double[order][];
        var logDeterminant = 0.0;
        for (var j = 0; j < order; j++)
        {
            basis[j] = [.. Enumerable.Range(0, times).Select(t => Math.Pow(t - (times - 1) / 2.0, j))];
            for (var k = 0; k < j; k++)
            {
                TensorPrimitives.MultiplyAdd(basis[k], -TensorPrimitives.Dot<double>(basis[j], basis[k]), basis[j], basis[j]);
            }

            var norm = TensorPrimitives.Norm<double>(basis[j]);
            TensorPrimitives.Divide(basis[j], norm, basis[j]);
            logDeterminant += 2 * Math.Log(norm);
        }

        var residual = TensorPrimitives.SumOfSquares<double>(y);
        var scores = basis.Select(column => Enumerable.Range(0, groups)
            .Select(g => TensorPrimitives.Dot<double>(y.AsSpan(g * times, times), column)).ToArray()).ToArray();
        foreach (var column in scores)
        {
            residual -= TensorPrimitives.SumOfSquares<double>(column);
            TensorPrimitives.Subtract(column, column.Average(), column);
        }

        var products = new double[order * order];
        for (var j = 0; j < products.Length; j++)
        {
            products[j] = TensorPrimitives.Dot<double>(scores[j / order], scores[j % order]);
        }

        var squares = SymmetricEigenDecomposition.ComputeEigenvalues<double>(new ReadOnlyTensorSpan<double>(products, [order, order]));
        var restricted = method == MixedModelMethod.RestrictedMaximumLikelihood;
        var between = restricted ? groups - 1 : groups;
        var freedom = groups * (times - order);
        var pooled = 0;
        while (pooled < order && squares[pooled] / between < residual / freedom)
        {
            residual += squares[pooled++];
            freedom += between;
        }

        var rows = restricted ? y.Length - order : y.Length;
        var deviance = rows * (1 + Math.Log(2 * Math.PI)) + freedom * Math.Log(residual / freedom);
        for (var j = pooled; j < order; j++)
        {
            deviance += between * Math.Log(squares[j] / between);
        }

        // REML also integrates over the coefficients of the columns, which have the determinant of X'X.
        return (-0.5 * (restricted ? deviance + order * Math.Log(groups) + logDeterminant : deviance), order - pooled);
    }
}
