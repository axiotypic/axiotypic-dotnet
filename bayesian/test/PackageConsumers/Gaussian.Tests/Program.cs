// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// The Bayesian half of the shared Gaussian test in docs/statistical-modelling-plan.md. The regression has an intercept
// and x, standard normal priors and a known observation variance of 1. The posterior is then normal, and arithmetic by
// hand gives its moments.

// Every exact value is a fraction or a short sum near 1, so this absolute tolerance allows for rounding only.
const double Tolerance = 1e-12;

// bayesian/eng/README.md explains how these limits were chosen before the first run. If a check fails, look for the
// cause. Another seed would hide it.
const double StandardErrors = 4;
const double LeastEffectiveSampleSize = 8000;
const double LargestRHat = 1.01;
const ulong SamplingSeed = 20261225;
const ulong SimulationSeed = 20261226;

var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([1d, 4, 4], name: "y");
ReadOnlyDataFrame future = [ReadOnlySeries.Create([2d], name: "x")];

var design = new DesignMatrixBuilder().Intercept().Continuous(x).Build();
var built = new RegressionSpec(design, Response.Gaussian(y), Link.Identity);
CheckDensity("builder", built);
CheckDensity("series formula", Gaussian(y).On(Intercept + x, Link.Identity));
CheckDraws(built);

void CheckDensity(string label, RegressionSpec spec)
{
    var rows = spec.Design.Schema.Transform(future);
    var (model, _) = Declare(spec);
    var posterior = model.Compile();

    // The log density of a normal posterior with precision P and mean m has the gradient -P (b - m). So three gradients
    // give both without any sampling.
    var origin = Gradient(posterior, [0, 0]);
    var first = Gradient(posterior, [1, 0]);
    var second = Gradient(posterior, [0, 1]);
    var (a, b, c, d) = (origin[0] - first[0], origin[0] - second[0], origin[1] - first[1], origin[1] - second[1]);
    var determinant = (a * d) - (b * c);
    var (intercept, slope) = (((d * origin[0]) - (b * origin[1])) / determinant,
        ((a * origin[1]) - (c * origin[0])) / determinant);
    Near(label, "posterior mean of the intercept", 9d / 4, intercept);
    Near(label, "posterior mean of the slope", 1, slope);
    Near(label, "posterior variance of the intercept", 1d / 4, d / determinant);
    Near(label, "posterior variance of the slope", 1d / 3, a / determinant);
    Near(label, "posterior covariance", 0, (0 - b) / determinant);
    Near(label, "posterior covariance, transposed", 0, (0 - c) / determinant);

    // At the coefficients 1 and 2 the squared residuals add up to 14 and the squared coefficients to 5. The density
    // has five normal factors, and each has the constant log(2 pi) / 2.
    var gradient = new double[2];
    Near(label, "log density", (-19 - (5 * Math.Log(2 * Math.PI))) / 2, posterior.Evaluate([1, 2], gradient));
    Near(label, "derivative for the intercept", 5, gradient[0]);
    Near(label, "derivative for the slope", -3, gradient[1]);

    // A model whose log density is the prior plus the prediction at 2. The prior is -(5 / 2) - log(2 pi) there, and has
    // the gradient [-1, -2].
    var probe = new Model();
    var coefficients = probe.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
    probe.AddLogDensity(spec.PredictMean(rows, coefficients));
    var prediction = probe.Compile().Evaluate([1, 2], gradient) + 2.5 + Math.Log(2 * Math.PI);
    Near(label, "prediction at 2 for the coefficients 1 and 2", 5, prediction);
    Near(label, "derivative of the prediction for the intercept", 1, gradient[0] + 1);
    Near(label, "derivative of the prediction for the slope", 2, gradient[1] + 2);
}

void CheckDraws(RegressionSpec spec)
{
    var (model, beta) = Declare(spec);
    model.Outcome("future", spec, spec.Design.Schema.Transform(future), beta, standardDeviation: 1);

    // Print the seeds first, so that they also show if the library itself throws.
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"draws, seeds: {SamplingSeed} for the sampler and {SimulationSeed} for the simulation"));

    var fit = model.Sample(new NutsOptions(SamplingSeed) { Chains = 4, Warmup = 1000, Draws = 20_000 });
    if (fit.Divergences != 0 || fit.MaximumDepthHits != 0)
    {
        throw new InvalidOperationException(
            $"sampler: found {fit.Divergences} divergences and {fit.MaximumDepthHits} trajectories at the depth limit.");
    }

    var likelihood = model.LogLikelihood(fit, "y");
    if (likelihood.Distribution != "Normal" || likelihood.Kind != LikelihoodKind.Density)
    {
        throw new InvalidOperationException("A Gaussian regression must report normal log densities.");
    }

    var intercept = fit["beta"].ByChain(0);
    var slope = fit["beta"].ByChain(1);
    var mean = model.PredictExpectedResponse(fit)["future"].ByChain();
    var observation = model.Simulate(fit, SimulationSeed)["future"].ByChain();

    // Each prediction must use the two coefficients of its own draw.
    foreach (var (chain, values) in mean.Index())
    {
        foreach (var (draw, value) in values.Index())
        {
            var expected = intercept[chain][draw] + (2 * slope[chain][draw]);
            if (!(Math.Abs(value - expected) <= Tolerance))
            {
                throw new InvalidOperationException(
                    $"draws: expected the mean at 2 to be {expected:R} in chain {chain}, draw {draw}, found {value:R}.");
            }
        }
    }

    Moments("intercept", intercept, 9d / 4, 1d / 4);
    Moments("slope", slope, 1, 1d / 3);
    // The product of two independent normal deviations has a variance equal to the product of their variances.
    var product = intercept.Zip(slope, (left, right) =>
        left.Zip(right, (u, v) => (u - (9d / 4)) * (v - 1)).ToArray()).ToArray();
    Average("covariance of intercept and slope", product, 0, Math.Sqrt(1d / 12));
    Moments("mean at 2", mean, 17d / 4, 19d / 12);
    Moments("new observation at 2", observation, 17d / 4, 31d / 12);

    // Each observation must belong to the draw with the same indices. Observations from other draws have the same mean
    // and variance, but lie further from the mean of this draw.
    var noise = observation.Zip(mean, (left, right) =>
        left.Zip(right, (u, v) => (u - v) * (u - v)).ToArray()).ToArray();
    Average("variance of the new observation about the mean of its draw", noise, 1, Math.Sqrt(2));
}

static (Model Model, CoefficientExpr Beta) Declare(RegressionSpec spec)
{
    var model = new Model();
    var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
    model.Observe("y", spec, beta, standardDeviation: 1);
    return (model, beta);
}

static double[] Gradient(CompiledModel target, double[] position)
{
    var gradient = new double[target.CoordinateCount];
    _ = target.Evaluate(position, gradient);
    return gradient;
}

// Checks the mean and the variance of draws that should be normal. The square of a normal deviation has the standard
// deviation sqrt(2) times the variance.
static void Moments(string name, IReadOnlyList<double[]> chains, double mean, double variance)
{
    Average($"mean of the {name}", chains, mean, Math.Sqrt(variance));
    var squares = chains.Select(chain => chain.Select(value => (value - mean) * (value - mean)).ToArray()).ToArray();
    Average($"variance of the {name}", squares, variance, Math.Sqrt(2) * variance);
}

// Checks an average over all draws. The bound uses the exact standard deviation and the least effective sample size, so
// it does not depend on the draws.
static void Average(string name, IReadOnlyList<double[]> chains, double expected, double standardDeviation)
{
    var rHat = ChainDiagnostics.SplitRHat(chains);
    var size = ChainDiagnostics.EffectiveSampleSize(chains);
    if (!(rHat <= LargestRHat) || !(size >= LeastEffectiveSampleSize))
    {
        throw new InvalidOperationException($"draws: the {name} has an R-hat of {rHat:R} and {size:R} effective draws.");
    }

    var bound = StandardErrors * standardDeviation / Math.Sqrt(LeastEffectiveSampleSize);
    var actual = chains.Average(chain => chain.Average());
    if (!(Math.Abs(actual - expected) <= bound))
    {
        throw new InvalidOperationException(
            $"draws: expected the {name} to be within {bound:R} of {expected:R}, found {actual:R}.");
    }

    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture, $"draws, {name}: within {bound:F4} of {expected:F4}"));
}

static void Near(string label, string name, double expected, double actual)
{
    // The comparison is false for NaN, so NaN fails too.
    if (!(Math.Abs(actual - expected) <= Tolerance))
    {
        throw new InvalidOperationException($"{label}: expected the {name} to be {expected:R}, found {actual:R}.");
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label}, {name}: {actual:F6}"));
}
