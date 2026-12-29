#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../../../test/Axiotypic.Statistics.Bayesian.Tests/PublishedRadon.cs
#:include ../Targets.cs
#:include ../Scoring.cs
#:include ../Counter.cs
#:include ../Work.cs
#:include ../Comparison.cs
#:include ../Machine.cs
#:include ../DiscountedAdam.cs
#:include ../StepTrial.cs
#:include ../OrbitChain.cs
#:include ../OrbitTrial.cs
#:include ../WalnutsTrajectory.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Statistics.Bayesian.Comparison;

var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var fixture = Path.Combine(directory, "../../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/published_posteriors.json");
var machine = Machine.Read();
var json = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

(Target Target, int Budget)[] cases =
[
    (Target.Funnel(true), 300000), (Target.Funnel(false), 100000),
    (Target.Gaussian(false), 100000), (Target.Gaussian(true), 160000),
    (OrbitTrial.StandardNormal(), 100000), (OrbitTrial.Regression(), 100000), (Target.Radon(fixture), 100000),
];

var exitCode = 0;
foreach (var (target, budget) in cases)
{
    for (ulong seed = 30000; seed <= 30004; seed++)
    {
        var first = seed % 2 == 0;
        foreach (var adaptive in new[] { first, !first })
        {
            try
            {
                var trial = OrbitTrial.Measure(target, seed, budget, adaptive, CancellationToken.None);
                if (seed != 30000)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { Machine = machine, Trial = trial }, json));
                }

                if (trial.Rates is null)
                {
                    exitCode = 1;
                }
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or ArithmeticException)
            {
                exitCode = 1;
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    Machine = machine,
                    Model = target.Name,
                    Seed = seed,
                    Adaptive = adaptive,
                    Budget = budget,
                    Failure = error.Message,
                }, json));
            }
        }
    }
}

return exitCode;
