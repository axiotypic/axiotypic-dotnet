// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SensitivityTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly NutsOptions s_options = new(435) { Chains = 2, Warmup = 250, Draws = 200 };

    [Fact]
    public void ConditionalPriorsAndTheMatrixDensityMatchTheDeclaredValues()
    {
        var model = new Model();
        var scale = model.Parameter("s", new HalfNormal(2));
        var spread = model.Parameter("tau", new LogNormal(Functions.Log(scale), 0.5));
        var z = model.Parameter("z", new Normal(0, 1), new Dimension("group", ["a", "b"]));
        var omega = model.CorrelationMatrix("omega", 3, CorrelationPrior.Lkj(2));
        var effects = model.Deterministic("effect", spread * z);
        model.Observe("y", new Normal(effects, 1), [1.0, -1]);
        model.Observe("x", new Normal(omega.Correlations, 2), [0.0, 0.2, -0.3]);
        var compiled = model.Compile();
        var fit = compiled.Sample(s_options, cancellationToken: Token);
        var prior = model.LogPrior(fit, Token);
        Assert.Same(fit, prior.Source);
        Assert.Equal(["s", "tau", "z", "omega"], prior.Names);
        Assert.True(prior.Total.Lengths.SequenceEqual([fit.Chains, fit.Draws]));
        var y = compiled.LogLikelihood(fit, "y", Token).AsTensorSpan();
        var x = compiled.LogLikelihood(fit, "x", Token).AsTensorSpan();
        string[] names = ["omega", "s", "tau"];
        var result = compiled.Sensitivity(fit, names, Token);
        names[0] = "z";
        Assert.Equal(["s", "tau", "omega"], result.PriorNames);
        Assert.Equal(fit.Summary(Token).Select(row => row.Name), result.Quantities.Select(row => row.Name));
        Assert.Contains(result.Quantities, row => row.Name == "z[b]" && row.Element == 1);

        for (var c = 0; c < fit.Chains; c++)
        {
            for (var d = 0; d < fit.Draws; d++)
            {
                var draw = fit.GetDraw(c, d);
                var s = draw["s"];
                var tau = draw["tau"];
                var a = draw["omega", 0];
                var b = draw["omega", 1];
                var r = draw["omega", 2];
                // For order 3 the normalizer is 1 / (B(1/2, 5/2)^2 B(1/2, 2)) = 16 / (3 pi²).
                var det = 1 + 2 * a * b * r - a * a - b * b - r * r;
                var matrix = Math.Log(16 * det / (3 * Math.PI * Math.PI));
                var half = Math.Log(2) + Gaussian(s, 2);
                var log = Gaussian(Math.Log(tau / s), 0.5) - Math.Log(tau);
                var standard = Gaussian(draw["z", 0], 1) + Gaussian(draw["z", 1], 1);
                // Allow for cancellation in the direct three-by-three determinant.
                Assert.Equal(half, prior["s"][c, d], 1e-12);
                Assert.Equal(log, prior["tau"][c, d], 1e-12);
                Assert.Equal(standard, prior["z"][c, d], 1e-12);
                Assert.Equal(matrix, prior["omega"][c, d], 1e-10);
                Assert.Equal(half + log + standard + matrix, prior.Total[c, d], 1e-10);
                Assert.Equal(0.01 * (half + log + matrix), result.StrongerPrior.RawLogWeights()[c, d], 1e-11);
                var joint = y[c, d, 0] + y[c, d, 1] + x[c, d, 0] + x[c, d, 1] + x[c, d, 2];
                Assert.Equal(-0.01 * joint, result.WeakerLikelihood.RawLogWeights()[c, d], 1e-12);
            }
        }

        static double Gaussian(double x, double sd) =>
            -Math.Log(Math.Sqrt(2 * Math.PI) * sd) - x * x / (2 * sd * sd);
    }

    // Reference: arviz-stats 1.4.0 psense_summary, 2026-12-26, Apache-2.0. Reproduction below.
    // Use the same ordered midpoint quantiles, so the only appreciable difference is tail smoothing.
    // Allow 0.0015 absolute in sensitivity, much smaller than the 0.05 screening threshold.
    [Theory]
    [InlineData(true, 0.0285196560, 0.0993692013)]
    [InlineData(false, 0.1285083869, 0.1285083869)]
    public void PowerScalingMatchesArviZAndTheExactChangesInMean(bool bounded, double prior, double likelihood)
    {
        var model = new Model();
        var name = bounded ? "p" : "mu";
        var value = model.Parameter(name, bounded ? new Beta(2, 2) : new Normal(0, 1));
        if (bounded)
        {
            model.Observe("y", new Binomial(value), Response.Binomial([6], 9));
        }
        else
        {
            model.Observe("y", new Normal(value, 1), [2.0]);
        }

        model.Deterministic("reflected", -value);
        model.Deterministic("constant", 7);
        var beta = new BetaDistribution(8, 5);
        var normal = new NormalDistribution(1, Math.Sqrt(0.5));
        var fit = AtQuantiles(model.Compile(), q =>
        {
            if (!bounded)
            {
                return normal.Quantile(q);
            }

            var p = beta.Quantile(q);
            return Math.Log(p / (1 - p));
        });
        var result = model.Sensitivity(fit, [name], Token);
        var row = result.Quantities[0];
        Assert.Equal(name, row.Name);
        Assert.Equal(prior, row.Prior, 0.0015);
        Assert.Equal(likelihood, row.Likelihood, 0.0015);
        Assert.Equal(row.Prior, result.Quantities[1].Prior);
        Assert.Equal(row.Likelihood, result.Quantities[1].Likelihood);
        Assert.Equal(0, result.Quantities[2].Prior);
        Assert.Equal(0, result.Quantities[2].Likelihood);

        var mean = fit[name].Draws().Average();
        foreach (var (power, changedPrior, changedData) in new[]
        {
            (0.99, result.WeakerPrior, result.WeakerLikelihood),
            (1.01, result.StrongerPrior, result.StrongerLikelihood),
        })
        {
            // Scaling Beta(2,2) gives Beta(7+t,4+t) after observing 6/9. Scaling the likelihood
            // gives Beta(2+6t,2+3t). For two unit normals the posterior mean is precision weighted.
            var baseline = bounded ? 8.0 / 13 : 1;
            CheckChange(changedPrior, (bounded ? (7 + power) / (11 + 2 * power) : 2 / (1 + power)) - baseline);
            CheckChange(changedData, (bounded ? (2 + 6 * power) / (4 + 9 * power) : 2 * power / (1 + power)) - baseline);
        }

        void CheckChange(UpdatedPosterior changed, double expected)
        {
            var check = changed.UpdateDiagnostics.WeightCheck;
            Assert.True(check.Passed, $"Pareto k = {check.ParetoK}");
            Assert.True(check.EffectiveSampleSize > 0.99 * fit.Chains * fit.Draws);
            // Allow for midpoint quadrature in both tails and replacing the largest weights by fitted values.
            // The smallest exact changes are about 0.00018 and 0.005, respectively.
            Assert.Equal(expected, changed[name].Summary().Mean - mean, bounded ? 1e-5 : 5e-5);
        }
    }

    // In scipy.stats 1.18.1 use q = ((arange(8192)*3001 % 8192 + 0.5)/8192).reshape(2,4096).
    // For p = beta.ppf(q,8,5) use beta.logpdf(p,2,2) and binom.logpmf(6,9,p).
    // For mu = norm.ppf(q,1,sqrt(0.5)) use norm.logpdf(mu) and norm.logpdf(2,mu).
    // Pass these as log_prior[name] and log_likelihood["y"] beside posterior[name] to
    // arviz_base.from_dict, then psense_summary(data, prior_var_names=[name], likelihood_var_names=["y"], round_to=10).
    private static Posterior AtQuantiles(CompiledModel model, Func<double, double> coordinate)
    {
        const int Draws = 4096;
        var options = new NutsOptions(435) { Chains = 2, Draws = Draws };
        var start = new LeapfrogIntegrator(model).CreateState([0], [0]);
        var warm = new NutsWarmupResult(start, new NutsTrajectory(start.Integrator, 1), 1, 0, 0, 0, 0, 0);
        var chains = new NutsChain[2];
        for (var c = 0; c < chains.Length; c++)
        {
            var positions = new double[Draws];
            for (var d = 0; d < Draws; d++)
            {
                var rank = (c * Draws + d) * 3001 % (2 * Draws);
                positions[d] = coordinate((rank + 0.5) / (2 * Draws));
            }

            chains[c] = new NutsChain(c, positions, new NutsDrawDiagnostics[Draws], warm);
        }

        return new NutsSample(options, 1, chains, model).ToPosterior(Token);
    }

    [Fact]
    public void RoundedProbabilitiesKeepTheLogDensityAndAUniformPriorHasNoEffect()
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(2, 2));
        model.Observe("y", new Binomial(p), Response.Binomial([6], 9));
        var fit = AtQuantiles(model.Compile(), q => q < 0.5 ? -800 : 800);
        var density = model.LogPrior(fit, Token);
        Assert.Equal(0, fit.GetDraw(0, 0)["p"]);
        Assert.Equal(1, fit.GetDraw(0, 2)["p"]);
        Assert.Equal(Math.Log(6) - 800, density.Total[0, 0], 1e-11);
        Assert.Equal(Math.Log(6) - 800, density.Total[0, 2], 1e-11);

        var uniform = new Model();
        p = uniform.Parameter("p", new Beta(1, 1));
        uniform.Observe("y", new Binomial(p), Response.Binomial([6], 9));
        var draws = uniform.Sample(s_options, cancellationToken: Token);
        var result = uniform.Sensitivity(draws, cancellationToken: Token);
        Assert.Equal(0, Assert.Single(result.Quantities).Prior);
        Assert.Equal(double.NegativeInfinity, result.WeakerPrior.UpdateDiagnostics.WeightCheck.ParetoK);
        Assert.Equal(double.NegativeInfinity, result.StrongerPrior.UpdateDiagnostics.WeightCheck.ParetoK);
    }

    [Fact]
    public void AUniformPriorHasConstantDensityRegardlessOfTheScaledLogit()
    {
        var model = new Model();
        var x = model.Parameter("x", new Uniform(-2, 3), new Dimension("pair", 2));
        model.Observe("y", new Normal(x, 1), [-1.0, 2.0]);
        var fit = model.Sample(s_options, cancellationToken: Token);
        var prior = model.LogPrior(fit, Token);
        Assert.Equal(-2 * Math.Log(5), prior["x"][0, 0]);
        var result = model.Sensitivity(fit, cancellationToken: Token);
        Assert.All(result.Quantities, row => Assert.Equal(0, row.Prior));
    }

    [Fact]
    public void ThePriorMattersMoreWhenTheMeasurementIsImprecise()
    {
        var weak = Check(10);
        var precise = Check(0.1);
        Assert.True(weak.Prior > 0.05 && weak.Likelihood < 0.01);
        Assert.True(precise.Prior < 0.01 && precise.Likelihood > 0.05);

        static ElementSensitivity Check(double sd)
        {
            var model = new Model();
            var mu = model.Parameter("mu", new Normal(0, 1));
            model.Observe("y", new Normal(mu, sd), [0.0]);
            var fit = model.Sample(s_options, cancellationToken: Token);
            return Assert.Single(model.Sensitivity(fit, cancellationToken: Token).Quantities);
        }
    }

    [Fact]
    public void OnlyACompleteOriginalFitAndUnambiguousFactorsCanBeScaled()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var z = model.FreeParameter("z");
        model.Observe("y", new Normal(x + z, 1), [1.0]);
        var fit = model.Sample(s_options, cancellationToken: Token);
        var prior = model.LogPrior(fit, Token);
        Assert.Equal(0, prior["z"][0, 0]);
        Assert.Throws<KeyNotFoundException>(() => prior["y"][0, 0]);
        Assert.Throws<ArgumentException>("source", () => model.LogPrior(fit.Keep("z"), Token));
        Assert.Throws<ArgumentException>("priorNames", () => model.Sensitivity(fit, [], Token));
        Assert.Throws<ArgumentException>("priorNames", () => model.Sensitivity(fit, ["x", "x"], Token));
        Assert.Throws<ArgumentException>("priorNames", () => model.Sensitivity(fit, ["y"], Token));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => model.LogPrior(fit, canceled.Token));
        Assert.Throws<OperationCanceledException>(() => model.Sensitivity(fit, cancellationToken: canceled.Token));
        model.AddLogDensity(-0.5 * z * z);
        Assert.Throws<ArgumentException>("source", () => model.Sensitivity(fit, cancellationToken: Token));
        var custom = model.Sample(s_options, cancellationToken: Token);
        var error = Assert.Throws<InvalidOperationException>(() => model.LogPrior(custom, Token));
        Assert.Contains("AddLogDensity", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => model.Sensitivity(custom, ["x"], Token));
    }
}
