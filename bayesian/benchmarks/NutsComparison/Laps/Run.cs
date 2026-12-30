#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../../../test/Axiotypic.Statistics.Bayesian.Tests/PublishedRadon.cs
#:include ../Machine.cs
#:include ../LapsSampler.cs
#:include ../LapsProblem.cs
#:include ../LapsTrial.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Comparison;

if (args is not ([] or ["--switch"]))
{
    Console.Error.WriteLine("Usage: Run.cs [--switch]");
    return 2;
}

const int Workers = 4;
const ulong FirstSeed = 5000;
var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var fixture = Path.Combine(directory, "../../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues",
    "published_posteriors.json");
var json = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };
Write(new { Machine = Machine.Read(), Workers });
var problems = LapsTrial.Problems(fixture, CancellationToken.None);
if (args is ["--switch"])
{
    foreach (var problem in problems)
    {
        (int Chains, ulong Seeds)[] sizes = problem.IsCostly ? [(256, 4), (1024, 2)] : [(256, 6), (4096, 3)];
        foreach (var (chains, seeds) in sizes)
        {
            foreach (var rules in new[] { LapsRules.Published, LapsRules.BlackJax })
            {
                for (ulong seed = 1; seed <= seeds; seed++)
                {
                    var options = new LapsOptions(seed, chains) { Rules = rules, Workers = Workers };
                    Write(LapsTrial.MeasureSwitch(problem, options, CancellationToken.None));
                }
            }
        }
    }

    return 0;
}

foreach (var problem in problems)
{
    var fits = new List<LapsFit>();
    var seeds = problem.IsCostly ? 8UL : 32UL;
    // Discard the first seed, which pays for compilation.
    for (var seed = FirstSeed - 1; seed < FirstSeed + seeds; seed++)
    {
        var nuts = new NutsOptions(seed) { MaxDegreeOfParallelism = Workers };
        var laps = new LapsOptions(seed, LapsTrial.Chains) { Workers = Workers };
        LapsFit[] pair = [LapsTrial.MeasureNuts(problem, nuts, CancellationToken.None),
            LapsTrial.MeasureLaps(problem, laps, CancellationToken.None)];
        if (seed >= FirstSeed)
        {
            fits.AddRange(pair);
            Array.ForEach(pair, Write);
        }
    }

    Write(LapsTrial.Summarize(fits));
}

return 0;

void Write(object record) => Console.WriteLine(JsonSerializer.Serialize(record, record.GetType(), json));
