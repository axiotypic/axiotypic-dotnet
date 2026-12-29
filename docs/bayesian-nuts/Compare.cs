#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:include Funnel.cs
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Funnel.CheckCoordinates();
string[] columns = ["coordinates", "target", "seed", "draws", "belowMinus3", "belowMinus6", "divergences",
    "depthHits", "mean", "sd", "rankRhat", "bulkEss", "tailEss", "totalEvaluations"];
Console.WriteLine(string.Join(',', columns));
foreach (var (centered, target) in new[] { (true, 0.8), (true, 0.99), (false, 0.8) })
{
    for (ulong seed = 412; seed < 422; seed++)
    {
        var density = new Funnel(centered);
        var settings = new NutsOptions(seed)
        {
            Chains = 4,
            Warmup = 500,
            Draws = 1000,
            TargetAcceptance = target,
            AdaptMass = true,
            MaxDepth = 10,
            MaxEnergyIncrease = 1000,
        };
        var result = NutsSampler.Sample(density, settings);
        var omega = new double[settings.Chains][];
        var divergences = 0;
        var hits = 0;
        foreach (var chain in result.Chains)
        {
            var values = new double[settings.Draws];
            omega[chain.Index] = values;
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = chain.Positions[i, 0];
                var reason = chain.Diagnostics[i].Termination;
                divergences += reason == NutsTermination.Divergence ? 1 : 0;
                hits += reason == NutsTermination.MaximumDepth ? 1 : 0;
            }
        }

        // Diagnose the four chains from one fit before pooling any counts across seeds.
        var ranks = ChainDiagnostics.EvaluateRanks(omega);
        var draws = omega.SelectMany(values => values).ToArray();
        var mean = draws.Average();
        var sd = Math.Sqrt(draws.Sum(x => (x - mean) * (x - mean)) / (draws.Length - 1));
        var name = centered ? "centered" : "noncentered";
        Console.WriteLine($"{name},{target},{seed},{draws.Length},{draws.Count(x => x < -3)},{draws.Count(x => x < -6)}," +
            $"{divergences},{hits},{mean:F5},{sd:F5},{ranks.RankNormalizedRHat:F5}," +
            $"{ranks.BulkEffectiveSampleSize:F2},{ranks.TailEffectiveSampleSize:F2},{density.Evaluations}");
    }
}
