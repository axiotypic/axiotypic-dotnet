#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

// A finger lands on water in six of nine independent tosses of a globe.
var model = new Model();
var p = model.Parameter("p", new Beta(1, 1));
model.Observe("water", new Binomial(p), Response.Binomial([6], 9));

// SamplePrior ignores the observation. Sample uses it.
var prior = model.SamplePrior(20_000, seed: 1);
var before = model.Simulate(prior, seed: 2)["water"].Summary();
var fit = model.Sample(new NutsOptions(3) { Chains = 4, Draws = 2000 });
var water = fit["p"].Summary();
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"Divergences: {fit.Divergences}");
page.WriteLine($"R-hat: {water.RankNormalizedRHat:F3}");
page.WriteLine($"Bulk ESS: {water.BulkEffectiveSampleSize:F0}");
page.Write(fit.CheckSampling());
page.WriteLine($"Mean probability of water: {water.Mean:F4}");

// Each draw gives an expected count of 9p. Simulating nine new tosses adds variation.
var expected = model.PredictExpectedResponse(fit)["water"].Summary();
var after = model.Simulate(fit, seed: 4)["water"].Summary();
(string Name, ElementSummary Count)[] hits = [("Prior", before), ("Expected", expected), ("Simulated", after)];
page.WriteTable(hits,
    new("Hits", row => row.Name),
    new("Mean", row => row.Count.Mean) { Format = "F4" },
    new("Variance", row => row.Count.StandardDeviation * row.Count.StandardDeviation) { Format = "F4" });

// Each statistic has its own sampling error. Choose a tolerance before inspecting the estimates.
const double tolerance = 0.01;
(string Name, MonteCarloPrecision Precision)[] statistics = [
    ("Above 0.5", fit["p"].ProbabilityPrecision(draw => draw > 0.5)),
    ("Median", fit["p"].QuantilePrecision(0.5)),
    ("SD", fit["p"].StandardDeviationPrecision())];
page.WriteLine($"Tolerance for the Monte Carlo standard error: {tolerance:F2}");
page.WriteTable(statistics,
    new("Statistic", row => row.Name),
    new("Estimate", row => row.Precision.Estimate) { Format = "F4" },
    new("MCSE", row => row.Precision.MonteCarloStandardError) { Format = "F4" },
    new("ESS", row => row.Precision.EffectiveSampleSize) { Format = "F0" },
    new("Within tolerance", row => row.Precision.Failure?.ToString() ?? (row.Precision.MeetsTolerance(tolerance) ? "yes" : "no")));
