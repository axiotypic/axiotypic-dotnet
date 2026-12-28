#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:include TutoringExample.cs
#:project ../numerics/src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
#:project ../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:project ../plot/src/Axiotypic.Plot/Axiotypic.Plot.csproj
#:project ../typography/src/Axiotypic.Typography.Fonts.DejaVuSans/Axiotypic.Typography.Fonts.DejaVuSans.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Run from the repository root with dotnet run --file docs/causal-modeling-reference.cs -c Release --
// The adjustment decision is by hand. See causal-modeling.md for the same check with a graph.
using Axiotypic.Engineering;
using Axiotypic.Statistics.Bayesian;

var example = TutoringExample.Run(new NutsOptions(8128));
var difference = example.Difference;
var error = example.StandardError;
Console.WriteLine($"Fitted pass probabilities {example.WithoutTutoring:F4} and {example.WithTutoring:F4}, " +
    $"difference {difference:F4}");
Console.WriteLine($"Standard error {error:F4}, approximate 95% confidence interval " +
    $"[{difference - 1.96 * error:F4}, {difference + 1.96 * error:F4}]");

var posterior = example.Posterior;
var effect = posterior["difference"].Summary(level: 0.95);
Console.WriteLine($"Posterior mean {effect.Mean:F4}, 95% credible interval [{effect.Lower:F4}, {effect.Upper:F4}]");
Console.WriteLine($"Rank R-hat {effect.RankNormalizedRHat:F4}, bulk ESS {effect.BulkEffectiveSampleSize:F0}, " +
    $"tail ESS {effect.TailEffectiveSampleSize:F0}, divergences {posterior.Divergences}, " +
    $"depth hits {posterior.MaximumDepthHits}");
