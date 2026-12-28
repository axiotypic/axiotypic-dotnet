#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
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
var culture = CultureInfo.InvariantCulture;
Console.WriteLine(string.Create(culture, $"Divergences {fit.Divergences}"));
Console.WriteLine(string.Create(culture, $"R-hat {water.RankNormalizedRHat:F3}"));
Console.WriteLine(string.Create(culture, $"Bulk ESS {water.BulkEffectiveSampleSize:F0}"));
Console.WriteLine(string.Create(culture, $"Mean probability of water {water.Mean:F4}"));

// Each draw gives an expected count of 9p. Simulating nine new tosses adds variation.
var expected = model.PredictExpectedResponse(fit)["water"].Draws();
var after = model.Simulate(fit, seed: 4)["water"].Draws();
Console.WriteLine(string.Create(culture, $"{"Hits",-10} {"Mean",10} {"Variance",9}"));
Print("Prior", before);
Print("Expected", expected);
Print("Simulated", after);

// Each statistic has its own sampling error. Choose a tolerance before inspecting the estimates.
const double tolerance = 0.01;
Console.WriteLine(string.Create(culture, $"{"Statistic",-14} {"Estimate",8} {"MCSE",7} {"ESS",7}   Within {tolerance:F2}"));
Precision("Above 0.5", fit["p"].ProbabilityPrecision(draw => draw > 0.5));
Precision("Median", fit["p"].QuantilePrecision(0.5));
Precision("SD", fit["p"].StandardDeviationPrecision());

static void Precision(string label, MonteCarloPrecision result)
{
    if (result.Failure is { } reason)
    {
        Console.WriteLine($"{label} unavailable  {reason}");
        return;
    }

    var meets = result.MeetsTolerance(tolerance) ? "yes" : "no";
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{label,-14} {result.Estimate,8:F4} {result.MonteCarloStandardError,7:F4} {result.EffectiveSampleSize,7:F0}   {meets}"));
}

static void Print(string label, double[] hits) =>
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{label,-10} {Stats.Mean<double>(hits),10:F4} {Stats.Variance<double>(hits),9:F4}"));
