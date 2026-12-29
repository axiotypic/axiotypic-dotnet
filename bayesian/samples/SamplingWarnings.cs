#!/usr/bin/env -S dotnet --
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../benchmarks/NutsComparison/Targets.cs
#:include ../benchmarks/NutsComparison/Counter.cs
#:include ../test/Axiotypic.Statistics.Bayesian.Tests/PublishedRadon.cs
#:include SamplingWarnings/*.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Warnings;
using Axiotypic.Statistics.Bayesian.WarningStudy;

const int Chains = 4;
const int Draws = 1000;
const int Trials = 20000;
double[] correlations = [0, 0.5, 0.6, 0.7, 0.8, 9.0 / 11];

// dotnet run --file bayesian/samples/SamplingWarnings.cs -c Release -- --study
// One JSON line per development fit. Reserve separate seeds for calibration and evaluation.
if (args is ["--study"])
{
    var failed = false;
    for (var i = 0; i < correlations.Length; i++)
    {
        var fit = new StationaryNormal(Chains, Draws, correlations[i]).Simulate(700001 + i);
        Console.WriteLine(fit.ToJson());
        failed |= fit.Failure is not null;
    }

    return failed ? 1 : 0;
}

if (args is ["--grid", var directory])
{
    return StationaryGrid.Run(directory, correlations);
}

if (args is ["dev" or "evaluate" or "calibrate" or "report" or "confirm" or "confirm-dev" or "compare", ..])
{
    Evaluation.Run(args);
    return 0;
}

if (args.Length != 0)
{
    Console.Error.WriteLine("Usage: SamplingWarnings.cs [--study | --grid <new-directory> | " +
        "dev | evaluate | calibrate | report | confirm-dev | confirm | compare]");
    return 2;
}

// Reproduce the guide's warning rates for the three checks that depend on the quantity.
var rows = new (double Ess, int Warnings, double Rate, double Any100, double Any1000)[correlations.Length];
Parallel.For(0, correlations.Length, i =>
{
    var random = new Philox(682, (uint)i);
    var rho = correlations[i];
    var process = new StationaryNormal(Chains, Draws, rho);
    var data = new double[Chains * Draws];
    var warnings = 0;
    for (var trial = 0; trial < Trials; trial++)
    {
        process.Fill(data, random);
        var ranks = ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(data, [Chains, Draws]));
        if (QuantityWarnings.Check(ranks, Chains, Draws).Any is true)
        {
            warnings++;
        }
    }

    var ess = Chains * Draws * (1 - rho) / (1 + rho);
    var rate = (double)warnings / Trials;
    double Any(int count) => 1 - Math.Pow(1 - rate, count);
    rows[i] = (ess, warnings, rate, Any(100), Any(1000));
});

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"Each row counts warnings in {Trials:N0} trials.");
page.WriteTable(rows,
    new("Mean ESS", row => row.Ess) { Format = "N0" },
    new("Warnings", row => row.Warnings),
    new("1 quantity", row => row.Rate) { Format = "P3" },
    new("Any of 100", row => row.Any100) { Format = "P2" },
    new("Any of 1,000", row => row.Any1000) { Format = "P2" });

return 0;
