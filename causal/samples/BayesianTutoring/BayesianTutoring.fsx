#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildBayesian.fs"
#load "../References.fsx"

#r "Axiotypic.Core.dll"
#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.Statistics.Bayesian.dll"
#r "Axiotypic.Causal.Bayesian.dll"

#load "../TutoringStudy.fs"

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Causal.Bayesian

// Give each coefficient an independent normal prior with mean 0 and standard deviation 2.
let comparison = TutoringStudy.compareTutoring ()
let prior = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let result = comparison.SampleLogistic(prior, NutsOptions(8128UL))
let posterior =
    match result.Posterior with
    | null -> failwith (result.Report.ToString())
    | fit -> fit

// Each draw compares tutoring with no tutoring for the same students.
for row in result.Summary do
    Console.WriteLine(FormattableString.Invariant $"{row.Measure} {row.Value:G6}")

let change = posterior["difference"].Summary(level = 0.95)
Console.WriteLine(FormattableString.Invariant $"95%% credible interval [{change.Lower:G6}, {change.Upper:G6}]")
Console.WriteLine(FormattableString.Invariant $"Posterior SD {change.StandardDeviation:G6}")
Console.WriteLine(FormattableString.Invariant $"Monte Carlo standard error {change.MonteCarloStandardError:G6}")

// Check the precision of the difference and the behavior of the sampler across the whole fit.
Console.WriteLine(FormattableString.Invariant $"Mean ESS {change.EffectiveSampleSize:G6}")
Console.WriteLine(FormattableString.Invariant $"Rank R-hat {change.RankNormalizedRHat:G6}")
Console.WriteLine(FormattableString.Invariant $"Bulk ESS {change.BulkEffectiveSampleSize:G6}")
Console.WriteLine(FormattableString.Invariant $"Tail ESS {change.TailEffectiveSampleSize:G6}")
printfn "Divergences %d" posterior.Divergences
printfn "Depth limit hits %d" posterior.MaximumDepthHits
printfn "Sampling checks passed %O" (posterior.CheckSampling().Passed)
