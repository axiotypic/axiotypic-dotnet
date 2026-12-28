// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GeneralizedLinearMixedModel;

namespace Axiotypic.Statistics.Regression;

// Fits that rounding error could decide: poorly conditioned predictors, large responses and large group effects.
public sealed partial class MixedModelTests
{
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Family.Poisson, MixedModelMethod.Laplace)]
    [InlineData(Family.Binomial, MixedModelMethod.Laplace)]
    [InlineData(Family.Gaussian, MixedModelMethod.MaximumLikelihood)]
    [InlineData(Family.Gaussian, MixedModelMethod.RestrictedMaximumLikelihood)]
    public void PredictorsFarFromZeroMatchTheirCenteredFit(Family family, MixedModelMethod method)
    {
        // A calendar year and a timestamp in seconds, each with its square. Moving the origin leaves the
        // coefficient of the square and the likelihood unchanged, including the REML determinant.
        foreach (var (origin, unit) in new[] { (2010.0, 1.0), (1.7e9, 86400.0) })
        {
            for (var seed = 1UL; seed <= 10; seed++)
            {
                foreach (var factorization in s_factorizations)
                {
                    var centered = Fit(Quadratic(family, seed, 0, unit), method, factorization: factorization).GetFitOrThrow();
                    var original = Fit(Quadratic(family, seed, origin, unit), method, factorization: factorization).GetFitOrThrow();
                    Success(centered);
                    Success(original);
                    var error = Math.Sqrt(centered.Covariance[2, 2]);
                    Assert.Equal(1, Math.Sqrt(original.Covariance[2, 2]) / error, 1e-5);
                    Assert.Equal(centered.Coefficients[2] / error, original.Coefficients[2] / error, 1e-4);
                    Assert.Equal(centered.LogLikelihood, original.LogLikelihood, 1e-6);
                }
            }
        }
    }

    [Fact]
    public void PredictorsThatRoundingSeparatesGiveNoEstimates()
    {
        // Even if a difference of 2^-48 gives full rank, rounding in the predictors can change the standard
        // error by up to 18%.
        const int rows = 12;
        for (var seed = 1UL; seed <= 40; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            var x = Enumerable.Range(0, rows).Select(_ => 2 * random.NextDouble() - 1).ToArray();
            var near = x.Select(v => v + Math.ScaleB(2 * random.NextDouble() - 1, -48)).ToArray();
            var y = x.Select((v, i) => v + Math.Sin(i / 3) + random.NextDouble()).ToArray();
            var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Continuous<double>("copy", near).Build();
            var fit = Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity).WithVarying(
                Groups(Enumerable.Range(0, rows).Select(i => i / 3).ToArray()), new DesignMatrixBuilder(rows).Intercept().Build()));
            Assert.IsNotType<MixedModelFit>(fit.Value);
        }
    }

    [Fact]
    public void SmallSampleInferenceIsIndependentOfThePredictorOrigin()
    {
        for (var seed = 1UL; seed <= 5; seed++)
        {
            var centered = Fit(Quadratic(Family.Gaussian, seed, 0, 1)).GetFitOrThrow();
            var original = Fit(Quadratic(Family.Gaussian, seed, 2010, 1)).GetFitOrThrow();
            var (expected, actual) = (centered.GetCoefficientTest(2), original.GetCoefficientTest(2));
            Assert.Equal(1, actual.DegreesOfFreedom / expected.DegreesOfFreedom, 1e-4);
            Assert.Equal(expected.Statistic, actual.Statistic, 1e-4);
            var (reference, adjusted) = (centered.KenwardRoger.GetCoefficientTest(2), original.KenwardRoger.GetCoefficientTest(2));
            Assert.Equal(1, adjusted.DegreesOfFreedom / reference.DegreesOfFreedom, 1e-4);
            Assert.Equal(reference.Statistic, adjusted.Statistic, 1e-4);
        }
    }

    [Theory]
    [InlineData(Family.Poisson, MixedModelMethod.Laplace)]
    [InlineData(Family.Gaussian, MixedModelMethod.MaximumLikelihood)]
    public void BootstrapIsIndependentOfThePredictorOrigin(Family family, MixedModelMethod method)
    {
        var expected = Compare(0);
        var actual = Compare(2010);
        Assert.Equal(0, expected.Failed);
        Assert.Equal(0, actual.Failed);
        Assert.Equal(expected.Statistic, actual.Statistic, 1e-6);
        Assert.Equal(expected.PValue, actual.PValue);

        ParametricBootstrapTest Compare(double origin)
        {
            var spec = Quadratic(family, 3, origin, 1);
            return ParametricBootstrapTest.Compare(Fit(spec.Without(spec.Design.Schema.Term("square")), method).GetFitOrThrow(), Fit(spec, method).GetFitOrThrow(),
                40, 17, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    public void ALargeMeanResponseChangesOnlyTheIntercept(MixedModelMethod method)
    {
        var shift = Math.ScaleB(1, 30);
        for (var seed = 1UL; seed <= 20; seed++)
        {
            var spec = Quadratic(Family.Gaussian, seed, 0, 1);
            // Keep few enough bits for the sum to be exact.
            var near = ((GaussianResponse)spec.Response).Values.ToArray().Select(v => Math.ScaleB(Math.Round(Math.ScaleB(v, 20)), -20)).ToArray();
            var expected = Fit(With(near), method).GetFitOrThrow();
            var actual = Fit(With(near.Select(v => v + shift).ToArray()), method).GetFitOrThrow();
            Success(expected);
            Success(actual);
            // Taking out the mean rounds each of the 96 residuals by up to 2^-23, against a standard deviation of 0.5.
            Assert.Equal(expected.LogLikelihood, actual.LogLikelihood, 1e-5);
            for (var j = 0; j < 3; j++)
            {
                var error = Math.Sqrt(expected.Covariance[j, j]);
                Assert.Equal(1, Math.Sqrt(actual.Covariance[j, j]) / error, 1e-5);
                Assert.Equal(expected.Coefficients[j] / error, (actual.Coefficients[j] - (j == 0 ? shift : 0)) / error, 1e-5);
            }

            RegressionSpec With(double[] values) => new RegressionSpec(spec.Design, Response.Gaussian(values), Link.Identity)
                .WithVarying(Groups(spec.Varying[0].Groups.Codes.ToArray()), spec.Varying[0].Design);
        }
    }

    [Theory]
    [InlineData(MixedModelMethod.MaximumLikelihood, 2)]
    [InlineData(MixedModelMethod.MaximumLikelihood, 6)]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 2)]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 6)]
    public void LargeGroupEffectsMatchTheAnalysisOfVariance(MixedModelMethod method, int groups)
    {
        // The likelihood depends on relative changes of the factor, so an absolute tolerance on its gradient
        // stops a search for a large one early. At the largest ratios the residuals also lose most of their
        // digits, unless the solver refines them. The solver allows an error of 5% for two groups.
        const int rows = 4;
        foreach (var ratio in new[] { 1e2, 1e4, 1e5, 1e6, 1e7 })
        {
            for (var seed = 1UL; seed <= 40; seed++)
            {
                var random = new Pcg64Dxsm(seed);
                var effects = Enumerable.Range(0, groups).Select(_ => ratio * NormalDistribution.Standard.Sample(random)).ToArray();
                var keys = Enumerable.Range(0, groups * rows).Select(i => i / rows).ToArray();
                var y = keys.Select(g => effects[g] + NormalDistribution.Standard.Sample(random)).ToArray();
                var design = new DesignMatrixBuilder(keys.Length).Intercept().Build();
                var fit = Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity).WithVarying(Groups(keys), design), method).GetFitOrThrow();

                var means = y.Chunk(rows).Select(v => v.Average()).ToArray();
                var center = means.Average();
                var degrees = method == MixedModelMethod.MaximumLikelihood ? groups : groups - 1;
                var error = Math.Sqrt(means.Sum(m => (m - center) * (m - center)) / degrees / groups);
                Success(fit);
                Assert.Equal(1, Math.Sqrt(fit.Covariance[0, 0]) / error, 0.06 / (groups - 1));
                Assert.Equal(center / error, fit.Coefficients[0] / error, 1e-6);
            }
        }
    }

    // Rounding in the factor of crossed groups grows with the square of the relative group effects. It hides the
    // last improvements in the likelihood of these fits, but not in its gradient. A search over 300 seeds found
    // them. Each stops short of convergence, with one factor or the other, unless the solver follows the gradient.
    [Theory]
    [InlineData(100, 142)]
    [InlineData(1000, 94)]
    [InlineData(10000, 5)]
    [InlineData(10000, 50)]
    [InlineData(10000, 234)]
    public void LargeCrossedEffectsMatchTheAnalysisOfVariance(double ratio, ulong seed)
    {
        const int rows = 40;
        const int columns = 16;
        var random = new Pcg64Dxsm(seed);
        var first = Enumerable.Range(0, rows).Select(_ => ratio * NormalDistribution.Standard.Sample(random)).ToArray();
        var second = Enumerable.Range(0, columns).Select(_ => ratio * NormalDistribution.Standard.Sample(random)).ToArray();
        var y = Enumerable.Range(0, rows * columns)
            .Select(i => first[i / columns] + second[i % columns] + NormalDistribution.Standard.Sample(random)).ToArray();
        var design = new DesignMatrixBuilder(y.Length).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(Groups(Enumerable.Range(0, y.Length).Select(i => i / columns).ToArray()), design)
            .WithVarying(GroupIndex.Create(Series.Create(Enumerable.Range(0, y.Length).Select(i => i % columns).ToArray(), name: "class"),
                Enumerable.Range(0, columns).ToArray()), design);

        // With one observation per cell, REML reproduces the mean squares of the two-way layout.
        var center = y.Average();
        var a = Enumerable.Range(0, rows).Select(i => Enumerable.Range(0, columns).Average(j => y[i * columns + j]) - center).ToArray();
        var b = Enumerable.Range(0, columns).Select(j => Enumerable.Range(0, rows).Average(i => y[i * columns + j]) - center).ToArray();
        var residual = y.Select((v, i) => v - center - a[i / columns] - b[i % columns]).Sum(v => v * v) / ((rows - 1) * (columns - 1));
        var error = Math.Sqrt(a.Sum(v => v * v) / (rows - 1) / rows + b.Sum(v => v * v) / (columns - 1) / columns - residual / y.Length);
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(spec, factorization: factorization).GetFitOrThrow();
            Success(fit);
            Assert.Equal(1, Math.Sqrt(fit.Covariance[0, 0]) / error, 0.005);
            Assert.Equal(1, fit.Dispersion / residual, 0.005);
        }
    }

    private static RegressionSpec Quadratic(Family family, ulong seed, double origin, double unit)
    {
        const int groups = 8;
        const int rows = 12;
        var random = new Pcg64Dxsm(seed);
        var x = new double[groups * rows];
        var eta = new double[x.Length];
        var keys = new int[x.Length];
        for (var g = 0; g < groups; g++)
        {
            var effect = 0.5 * NormalDistribution.Standard.Sample(random);
            for (var i = g * rows; i < (g + 1) * rows; i++)
            {
                keys[i] = g;
                var step = (int)(21 * random.NextDouble()) - 10;
                x[i] = origin + unit * step;
                eta[i] = 1 + effect + 0.03 * step - 0.004 * step * step;
            }
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x)
            .Continuous<double>("square", x.Select(v => v * v).ToArray()).Build();
        var spec = family switch
        {
            Family.Gaussian => new RegressionSpec(design,
                Response.Gaussian(eta.Select(v => v + 0.5 * NormalDistribution.Standard.Sample(random)).ToArray()), Link.Identity),
            Family.Binomial => new RegressionSpec(design,
                Response.Binomial(eta.Select(v => random.NextBinomial(8, 1 / (1 + Math.Exp(-v)))).ToArray(), 8), Link.Logit),
            _ => new RegressionSpec(design, Response.Poisson(eta.Select(v => random.NextPoisson(Math.Exp(v))).ToArray()), Link.Log),
        };
        return spec.WithVarying(Groups(keys), new DesignMatrixBuilder(keys.Length).Intercept().Build());
    }
}
