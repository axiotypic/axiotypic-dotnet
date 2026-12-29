#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// In a checkout, BuildBayesian publishes the shared library before F# Interactive loads the assemblies.
#load "../../../eng/samples/Sample.fs"
#load "../BuildBayesian.fs"
#load "../References.fsx"

#r "Axiotypic.Core.dll"
#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.Statistics.Bayesian.dll"
#r "Axiotypic.MachineLearning.Bayesian.dll"

#load "../AgeAndGroup.fs"

open System
open System.Globalization
open Axiotypic.Statistics.Bayesian
open Axiotypic.MachineLearning.Bayesian
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
// The training rows give successes out of ten trials at ages 8, 10 and 12 in three groups.
// Keep this bound formula for the whole calculation. It records how to center age and encode group.
let spec = AgeAndGroup.spec
let model = Model()
// Each of the six coefficients has a normal prior with mean zero and standard deviation two.
// A draw keeps the intercept, age slope and the four differences from group A together.
let prior = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let beta = model.Coefficients("beta", spec.Design.Schema, prior)
model.Observe("hits", spec, beta)
// Each chain adapts during warmup. The four chains then contribute 1,000 draws each.
let posterior = model.Sample(NutsOptions(42UL, Chains = 4, Warmup = 500, Draws = 1000))

printfn "Divergences %d" posterior.Divergences
printfn "Depth limit hits %d" posterior.MaximumDepthHits
printfn "Sampling checks passed %O" (posterior.CheckSampling().Passed)

// For each draw, compare age 12 in group B with the average prediction for the nine reference rows.
// Probability means the chance of one success in one trial, even though each training row has ten trials.
let query = AgeAndGroup.queries.SliceRows(0, 1)
let result = PosteriorShap.Exact(spec, posterior, "beta", AgeAndGroup.reference, query, PredictionScale.Probability)
printfn "Reference mean %.2f%%" (100. * result.SummarizeBaseValue(0).Mean)
printfn "Prediction %.2f%%" (100. * result.SummarizePrediction(0).Mean)

for i in 0 .. result.InputNames.Length - 1 do
    // A change of 0.04 adds four percentage points. ProbabilityPositive measures how often the
    // change is above zero, regardless of size. This fit gives every draw the same weight.
    let change = result.SummarizeContribution(0, i, level = 0.95)
    printfn "%s %.2f percentage points" result.InputNames[i] (100. * change.Mean)
    printfn "95%% credible interval [%.2f, %.2f]" (100. * change.Lower) (100. * change.Upper)
    printfn "Probability positive %.1f%%" (100. * change.ProbabilityPositive)

    // Keep each chain in draw order so the diagnostics can detect dependence between successive draws.
    // The tensor takes four indices together. The third index, 0n, selects our only query.
    let chains =
        Array.init result.Chains (fun chain ->
            Array.init result.Draws (fun draw ->
                let index = ReadOnlySpan<nativeint> [| nativeint chain; nativeint draw; 0n; nativeint i |]
                result.Values[index]))

    // Effective sample size estimates how many independent draws would give similar precision.
    // Divide the standard deviation by the square root of that size to estimate the error in the mean.
    let ranks = ChainDiagnostics.EvaluateRanks chains
    let sd = Stats.StandardDeviation<float>(ReadOnlySpan(Array.concat chains))
    let error = sd / sqrt (ChainDiagnostics.EffectiveSampleSize chains)
    printfn "Monte Carlo standard error %.4f percentage points" (100. * error)
    printfn "Rank R-hat %.5f" ranks.RankNormalizedRHat
    printfn "Bulk ESS %.1f" ranks.BulkEffectiveSampleSize
    printfn "Tail ESS %.1f" ranks.TailEffectiveSampleSize

// The final table ranks absolute contributions. The signed summaries above show direction.
Console.Write(result)
