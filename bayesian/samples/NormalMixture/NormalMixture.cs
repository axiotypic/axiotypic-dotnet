#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include NormalMixtureModel.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

// Both instruments measure a known zero, with standard deviations of 1 and 5.
double[] readings = [0.1, -0.2, 4];
var model = NormalMixtureModel.Build(readings);
var fit = model.Sample(new NutsOptions(279));
var p = fit["p"].Summary();
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"{fit.Divergences} divergences, R-hat {p.RankNormalizedRHat:F3}");
page.WriteLine($"Mean precise fraction: {p.Mean:F4}");

// Each mean averages the conditional probability for one reading with the posterior draw weights.
var rows = readings.Select((reading, i) => (Reading: reading, Precise: fit["precise"].Summary(i).Mean));
page.WriteTable(rows,
    new("Reading", row => row.Reading) { Format = "F1" },
    new("Precise", row => row.Precise) { Format = "F6" },
    new("Coarse", row => 1 - row.Precise) { Format = "F6" });
