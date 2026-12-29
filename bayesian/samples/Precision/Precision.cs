#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;

// Three measurements with known standard deviation 1. The posterior for the signal is Normal(0.75, 0.5).
var model = new Model();
var signal = model.Parameter("signal", new Normal(0, 1));
model.Observe("reading", new Normal(signal, 1), [0.5, 1.0, 1.5]);
var fit = model.Sample(new NutsOptions(720) { Chains = 4, Warmup = 500, Draws = 1000 });
var x = fit.Quantities.Single();

// Check the sampler separately. Each tolerance is in the units of the reported number.
// A run with no exceedances leaves the precision of the last probability unknown.
(string Quantity, MonteCarloPrecision Precision, double Tolerance)[] rows = [
    ("P(signal > 1)", x.ProbabilityPrecision(value => value > 1), 0.02),
    ("Median", x.QuantilePrecision(0.5), 0.02),
    ("95th percentile", x.QuantilePrecision(0.95), 0.01),
    ("Standard deviation", x.StandardDeviationPrecision(), 0.01),
    ("P(signal > 5)", x.ProbabilityPrecision(value => value > 5), 0.01)];

using var page = new ConsoleContentWriter(Console.Out);
page.Write(fit.CheckSampling());
page.WriteTable(rows,
    new("Quantity", row => row.Quantity),
    new("Estimate", row => row.Precision.Estimate) { Format = "F4" },
    new("ESS", row => row.Precision.EffectiveSampleSize) { Format = "F0" },
    new("MCSE", row => row.Precision.MonteCarloStandardError) { Format = "F4" },
    new("Tolerance", row => row.Tolerance) { Format = "F2" },
    new("Met", row => row.Precision.MeetsTolerance(row.Tolerance)),
    new("Failure", row => row.Precision.Failure));
