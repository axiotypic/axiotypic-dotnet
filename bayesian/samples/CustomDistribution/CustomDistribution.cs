#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// A sensor reads a reference temperature twelve times. How much of its error is systematic?
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

// Each input can vary by row. The density and generator receive them in the same order.
static CustomDistribution Gaussian(Expr mu, Expr sd) =>
    new("My normal", DistributionSupport.Real, [mu, sd], (x, p) =>
    {
        var z = (x - p[0]) / p[1];
        return -0.5 * z * z - Functions.Log(p[1]) - (0.5 * Math.Log(2 * Math.PI));
    }, draw: (p, rng) => Math.FusedMultiplyAdd(p[1], NormalDistribution.Standard.Sample(rng), p[0]),
        mean: mu);

// An exponential prior of rate 1 for the noise SD. The model adds the log Jacobian for positive values.
var generator = new ExponentialDistribution(1);
var noisePrior = new CustomDistribution("My exponential", DistributionSupport.Positive, [],
    (x, _) => -x, draw: (_, rng) => generator.Sample(rng), mean: 1);

// Synthetic errors in degrees, each reading minus the reference temperature.
double[] errors = [-0.5, 0, 0.25, 0.5, 0.75, 1, 1, 1.25, 1.5, 1.75, 2, 2.5];
var model = new Model();
var bias = model.Parameter("bias", Gaussian(0, 2));
var noise = model.Parameter("noise", noisePrior);
var error = Gaussian(bias, noise);
model.Observe("errors", error, errors);
model.Outcome("next", error, 1);

var prior = model.SamplePrior(20_000, seed: 1);
var fit = model.Sample(new NutsOptions(2) { Chains = 4, Warmup = 500, Draws = 1000 });
var highest = fit.Summary().Max(row => row.RankNormalizedRHat);
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"{fit.Divergences} divergences, highest rank-normalized R-hat {highest:F3}");
page.WriteTable([("Prior", prior["noise"].Summary()), ("Posterior", fit["noise"].Summary())],
    new("Stage", row => row.Item1), new("Mean noise SD", row => row.Item2.Mean) { Format = "F4" });

// The expected error is the bias. A single future reading also has measurement noise.
var expected = model.PredictExpectedResponse(fit)["next"].Summary();
var simulated = model.Simulate(fit, seed: 3)["next"].Summary();
page.WriteTable([("Expected", expected), ("Simulated", simulated)],
    new("Prediction", row => row.Item1),
    new("Mean", row => row.Item2.Mean) { Format = "F4" },
    new("SD", row => row.Item2.StandardDeviation) { Format = "F4" });

// Keep every normalizing constant in Gaussian so that each held-out reading gets its full log density.
var loo = model.LogLikelihood(fit, "errors").Loo();
page.WriteTable(loo.Pointwise,
    new("Reading", row => row.Unit + 1),
    new("Error", row => errors[row.Unit]) { Format = "F2" },
    new("LOO log score", row => row.Elpd) { Format = "F4" });
page.WriteLine($"Total LOO log score: {loo.Elpd:F4}");
page.WriteLine($"Warnings: {loo.WarningCount}");
