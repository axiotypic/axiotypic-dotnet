#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;

using var page = new ConsoleContentWriter(Console.Out);

// The model has one center, and these readings have two.
Refit("One center", OneCenter, [-10.6, -10.2, -9.9, -9.7, -9.4, 9.3, 9.8, 10.1, 10.3, 10.7], 41);

// The model suits the readings, but its coordinates are hard to sample.
Refit("Clinic effects", ClinicEffects, [5.5, 4.5, 5.25, 4.75, 5.1, 4.9, 5.3, 4.7], 41);

static Model OneCenter(double[] readings)
{
    var model = new Model();
    var center = model.Parameter("center", new Normal(0, 20));
    model.Observe("y", new StudentT(1, center, 1), readings);
    return model;
}

static Model ClinicEffects(double[] readings)
{
    var model = new Model();
    var spread = model.Parameter("spread", new HalfNormal(5));
    var effect = model.Parameter("effect", new Normal(5, spread), new Dimension("clinic", readings.Length));
    model.Observe("y", new Normal(effect, 2), readings);
    return model;
}

// Fit the readings. After a failure, fit them again, then fit three simulated datasets. Only the seed changes.
void Refit(string heading, Func<double[], Model> build, double[] readings, ulong seed)
{
    const int Datasets = 3;
    page.WriteHeading(1, heading);
    var model = build(readings);
    var original = model.Sample(new NutsOptions(seed));
    List<Attempt> attempts = [new("Original", null, null, null, seed, original)];
    if (!original.CheckSampling().Passed)
    {
        attempts.Add(new("Same data again", null, null, null, seed + 1, model.Sample(original.Options with { Seed = seed + 1 })));

        // Take the draws from the chain with the highest mean log density, a third of the chain apart.
        var chain = Enumerable.Range(0, original.Chains).MaxBy(c => original.Statistics(c).ToArray().Average(d => d.LogDensity));
        for (var i = 1; i <= Datasets; i++)
        {
            var draw = (i * original.DrawsPerChain / Datasets) - 1;
            var dataSeed = seed + 100 + (ulong)i;
            var fitSeed = seed + 200 + (ulong)i;
            var simulated = model.Simulate(original, dataSeed);
            var row = simulated.GetDraw(chain, draw);
            double[] y = [.. Enumerable.Range(0, simulated["y"].ElementCount).Select(e => row["y", e])];
            attempts.Add(new($"Simulated {i}", chain, draw, dataSeed, fitSeed, build(y).Sample(original.Options with { Seed = fitSeed })));
        }
    }

    page.WriteTable(attempts,
        new("Data", a => a.Data),
        new("Chain", a => a.Chain),
        new("Draw", a => a.Draw),
        new("Data seed", a => a.DataSeed),
        new("Fit seed", a => a.FitSeed),
        new("Largest R-hat", a => a.Fit.Quantities.Max(q => q.Variable.Summary(q.Element).RankNormalizedRHat)) { Format = "F2" },
        new("Divergences", a => a.Fit.Divergences),
        new("Findings", a => a.Fit.CheckSampling().Findings.Count),
        new("Passed", a => a.Fit.CheckSampling().Passed));

    var passed = attempts.Count(a => a.DataSeed is not null && a.Fit.CheckSampling().Passed);
    page.WriteLine(attempts.Count == 1 ? "The fit passed, so there is nothing to compare."
        : $"The failure did not recur in {passed} of {Datasets} simulated datasets.");
}

internal sealed record Attempt(string Data, int? Chain, int? Draw, ulong? DataSeed, ulong FitSeed, Posterior Fit);
