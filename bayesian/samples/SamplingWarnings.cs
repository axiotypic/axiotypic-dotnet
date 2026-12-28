#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Bayesian.NutsComparison
#:project ../src/Axiotypic.Bayesian/Axiotypic.Bayesian.csproj
#:include ../benchmarks/NutsComparison/Targets.cs
#:include ../benchmarks/NutsComparison/Counter.cs
#:include ../test/Axiotypic.Bayesian.Tests/PublishedRadon.cs
#:include SamplingWarnings/*.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Bayesian;
using Axiotypic.Bayesian.Warnings;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;

if (args.Length != 0)
{
    CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
    Study.Run(args);
    return;
}

// Reproduce the guide's warning rates for the three checks that depend on the quantity.
// A stationary Gaussian process has no NUTS trajectories or energies.
const int Chains = 4;
const int Draws = 1000;
const int Trials = 20000;
var limits = new SamplingCheckOptions();
double[] correlations = [0, 0.5, 0.6, 0.7, 0.8, 9.0 / 11];
var rows = new string[correlations.Length];
Parallel.For(0, correlations.Length, i =>
{
    var random = new Philox(682, (uint)i);
    var rho = correlations[i];
    var scale = Math.Sqrt(1 - rho * rho);
    var data = new double[Chains * Draws];
    var warnings = 0;
    for (var trial = 0; trial < Trials; trial++)
    {
        NormalDistribution.Standard.Sample(data.AsSpan(), random);
        for (var chain = 0; chain < Chains; chain++)
        {
            // The first draw already has the stationary distribution.
            var values = data.AsSpan(chain * Draws, Draws);
            for (var j = 1; j < values.Length; j++)
            {
                values[j] = rho * values[j - 1] + scale * values[j];
            }
        }

        var ranks = ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(data, [Chains, Draws]));
        if (!(ranks.RankNormalizedRHat <= limits.MaxRHat &&
            ranks.BulkEffectiveSampleSize >= Chains * limits.MinEssPerChain &&
            ranks.TailEffectiveSampleSize >= Chains * limits.MinEssPerChain))
        {
            warnings++;
        }
    }

    var ess = Chains * Draws * (1 - rho) / (1 + rho);
    var rate = (double)warnings / Trials;
    double Any(int count) => 1 - Math.Pow(1 - rate, count);
    rows[i] = string.Create(CultureInfo.InvariantCulture,
        $"| {ess:N0} | {warnings} | {rate:P3} | {Any(100):P2} | {Any(1000):P2} |");
});

foreach (var row in rows)
{
    Console.WriteLine(row);
}
