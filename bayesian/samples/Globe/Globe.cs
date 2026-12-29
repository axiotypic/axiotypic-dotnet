#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

// A finger lands on water in six of nine independent tosses of a globe.
var model = new Model();
var p = model.Parameter("p", new Beta(1, 1));
model.Observe("water", new Binomial(p), Response.Binomial([6], 9));

// SamplePrior ignores the observation. Sample uses it.
var prior = model.SamplePrior(20_000, seed: 1);
var before = model.Simulate(prior, seed: 2)["water"].Draws();
var fit = model.Sample(new NutsOptions(3) { Chains = 4, Draws = 2000 });
var water = fit["p"].Summary();
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"{fit.Divergences} divergences, R-hat {water.RankNormalizedRHat:F3}");
page.WriteLine($"Bulk ESS: {water.BulkEffectiveSampleSize:F0}");
page.WriteLine($"Mean probability of water: {water.Mean:F4}");

// Each draw gives an expected count of 9p. Simulating nine new tosses adds variation.
var expected = model.PredictExpectedResponse(fit)["water"].Draws();
var after = model.Simulate(fit, seed: 4)["water"].Draws();
page.WriteTable([("Prior", before), ("Expected", expected), ("Simulated", after)],
    new("Hits", row => row.Item1),
    new("Mean", row => Stats.Mean<double>(row.Item2)) { Format = "F4" },
    new("Variance", row => Stats.Variance<double>(row.Item2)) { Format = "F4" });

// Each statistic has its own sampling error. Choose a tolerance before inspecting the estimates.
const double tolerance = 0.01;
var within = page.Options.Text($"Within {tolerance:F2}").ToString();
(string Name, MonteCarloPrecision Result)[] statistics =
[
    ("Above 0.5", fit["p"].ProbabilityPrecision(draw => draw > 0.5)),
    ("Median", fit["p"].QuantilePrecision(0.5)),
    ("SD", fit["p"].StandardDeviationPrecision()),
];
page.WriteTable(statistics,
    new("Statistic", row => row.Name),
    new("Estimate", row => row.Result.Estimate) { Format = "F4" },
    new("MCSE", row => row.Result.Failure is null ? row.Result.MonteCarloStandardError : null) { Format = "F4" },
    new("ESS", row => row.Result.Failure is null ? row.Result.EffectiveSampleSize : null) { Format = "F0" },
    new(within, row => row.Result.Failure?.ToString() ?? (row.Result.MeetsTolerance(tolerance) ? "yes" : "no")));
