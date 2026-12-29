#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian;

// Three measurements with known standard deviation 1. The posterior for the signal is Normal(0.75, 0.5).
var model = new Model();
var signal = model.Parameter("signal", new Normal(0, 1));
model.Observe("reading", new Normal(signal, 1), [0.5, 1.0, 1.5]);
var fit = model.Sample(new NutsOptions(720) { Chains = 4, Warmup = 500, Draws = 1000 });
var x = fit.Quantities.Single();

// Check the sampler separately. Each tolerance is in the units of the reported number.
Console.WriteLine($"Sampling checks passed: {fit.CheckSampling().Passed}{Environment.NewLine}" +
    "Quantity | Estimate | ESS | MCSE | Tolerance | Met");
Report("P(signal > 1)", x.ProbabilityPrecision(value => value > 1), 0.02);
Report("Median", x.QuantilePrecision(0.5), 0.02);
Report("95th percentile", x.QuantilePrecision(0.95), 0.01);
Report("Standard deviation", x.StandardDeviationPrecision(), 0.01);

// A run with no exceedances leaves the precision of this probability unknown.
Report("P(signal > 5)", x.ProbabilityPrecision(value => value > 5), 0.01);

static void Report(string name, MonteCarloPrecision result, double tolerance)
{
    var met = result.MeetsTolerance(tolerance);
    var estimate = result.Estimate;
    var size = result.EffectiveSampleSize;
    var error = result.MonteCarloStandardError;
    if (result.Failure is { } reason)
    {
        Console.WriteLine(FormattableString.Invariant($"{name} | {estimate:F4} | - | {reason} | {tolerance:F2} | {met}"));
        return;
    }

    Console.WriteLine(FormattableString.Invariant($"{name} | {estimate:F4} | {size:F0} | {error:F4} | {tolerance:F2} | {met}"));
}
