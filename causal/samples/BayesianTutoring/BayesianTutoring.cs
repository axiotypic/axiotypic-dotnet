#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Bayesian/Axiotypic.Causal.Bayesian.csproj
#:include ../TutoringStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Bayesian;
using Axiotypic.Statistics.Bayesian;

// Give each coefficient an independent normal prior with mean 0 and standard deviation 2.
var comparison = TutoringStudy.Compare();
var result = comparison.SampleLogistic(new Normal(0, 2), new NutsOptions(8128));
var posterior = result.Posterior ?? throw new InvalidOperationException(result.Report.ToString());

// Each draw compares tutoring with no tutoring for the same students.
foreach (var row in result.Summary)
{
    Console.WriteLine(FormattableString.Invariant($"{row.Measure} {row.Value:G6}"));
}

var change = posterior["difference"].Summary(level: 0.95);
Console.WriteLine(FormattableString.Invariant($"95% credible interval [{change.Lower:G6}, {change.Upper:G6}]"));
Console.WriteLine(FormattableString.Invariant($"Posterior SD {change.StandardDeviation:G6}"));
Console.WriteLine(FormattableString.Invariant($"Monte Carlo standard error {change.MonteCarloStandardError:G6}"));

// Check the precision of the difference and the behavior of the sampler across the whole fit.
Console.WriteLine(FormattableString.Invariant($"Mean ESS {change.EffectiveSampleSize:G6}"));
Console.WriteLine(FormattableString.Invariant($"Rank R-hat {change.RankNormalizedRHat:G6}"));
Console.WriteLine(FormattableString.Invariant($"Bulk ESS {change.BulkEffectiveSampleSize:G6}"));
Console.WriteLine(FormattableString.Invariant($"Tail ESS {change.TailEffectiveSampleSize:G6}"));
Console.WriteLine($"Divergences {posterior.Divergences}");
Console.WriteLine($"Depth limit hits {posterior.MaximumDepthHits}");
Console.WriteLine($"Sampling checks passed {posterior.CheckSampling().Passed}");
