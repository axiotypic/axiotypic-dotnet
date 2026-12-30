#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include DiffusionModel.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How fast does evidence build up, and how much of it does a person want before choosing?
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

// Simulate 200 trials, so that we know the answer. The delay and the response times are in seconds.
string[] names = ["drift", "boundary", "delay"];
double[] truth = [1, 1.3, 0.3];
var random = new Philox(1433);
double[] trials = [.. Enumerable.Range(0, 200).Select(_ => DiffusionModel.Draw(truth, random))];

// Fit the density that works at every time, then the one that fails when the boundary distance is small. Start two
// chains near the false answer of the second density.
double[] starts = [0.03, 0.03, 1, 1];
double[][] positions = [.. starts.Select(DiffusionModel.Start)];
var options = new NutsOptions(1434) { Chains = starts.Length };
var model = DiffusionModel.Build(trials, DiffusionModel.Trial);
var fit = model.Sample(options, positions);
var trap = DiffusionModel.Build(trials, (drift, boundary, delay) => DiffusionModel.ShortSeriesOnly(drift, boundary, delay))
    .Sample(options, positions);

using var page = new ConsoleContentWriter(Console.Out);
page.WriteHeading(1, "Mean boundary distance in each chain");
page.WriteTable(Enumerable.Range(0, starts.Length),
    new("Chain", chain => chain),
    new("Start", chain => starts[chain]) { Format = "F2" },
    new("Both series", chain => fit["boundary"].ByChain()[chain].Average()) { Format = "F3" },
    new("11 terms", chain => trap["boundary"].ByChain()[chain].Average()) { Format = "F3" });

page.WriteHeading(1, "Sampling check with 11 terms");
page.WriteLine($"Divergences: {trap.Divergences}");
page.Write(trap.CheckSampling());

page.WriteHeading(1, "Sampling check with both series");
page.WriteLine($"Divergences: {fit.Divergences}");
page.Write(fit.CheckSampling());

page.WriteHeading(1, "Estimates with both series");
page.WriteTable(names.Select((name, i) => (Name: name, Truth: truth[i], Summary: fit[name].Summary())),
    new("Parameter", row => row.Name),
    new("Truth", row => row.Truth) { Format = "F2" },
    new("Mean", row => row.Summary.Mean) { Format = "F3" },
    new("SD", row => row.Summary.StandardDeviation) { Format = "F3" },
    new("5%", row => row.Summary.Lower) { Format = "F3" },
    new("95%", row => row.Summary.Upper) { Format = "F3" });

// Simulate 200 new trials from each posterior draw. Does the model reproduce what the observed trials look like?
var check = model.CheckPredictions(fit, "trials", seed: 1435);
(string Name, PredictiveStatistic Statistic)[] statistics = [
    ("Share of upper choices", check.Statistic(values => values.ToArray().Average(trial => trial > 0 ? 1.0 : 0))),
    ("Median response time", check.Statistic(values => ResponseTime(values, 0.5))),
    ("90% response time", check.Statistic(values => ResponseTime(values, 0.9)))];
page.WriteHeading(1, "Simulated trials from the fit");
page.WriteTable(statistics.Select(row => (row.Name, row.Statistic.Observed, Simulated: row.Statistic.Replicated.Summary())),
    new("Statistic", row => row.Name),
    new("Observed", row => row.Observed) { Format = "F3" },
    new("Mean", row => row.Simulated.Mean) { Format = "F3" },
    new("5%", row => row.Simulated.Lower) { Format = "F3" },
    new("95%", row => row.Simulated.Upper) { Format = "F3" });

// The smallest response time that at least this share of the trials do not exceed.
static double ResponseTime(ReadOnlySpan<double> trials, double share)
{
    double[] times = [.. trials.ToArray().Select(Math.Abs).Order()];
    return times[(int)Math.Ceiling(share * times.Length) - 1];
}
