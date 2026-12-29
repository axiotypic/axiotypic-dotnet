#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let spec = AgeAndGroup.spec
let model = Model()
let prior = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let beta = model.Coefficients("beta", spec.Design.Schema, prior)
model.Observe("hits", spec, beta)
let posterior = model.Sample(NutsOptions(42UL, Chains = 4, Warmup = 500, Draws = 1000))

printfn "Divergences %d" posterior.Divergences
printfn "Depth limit hits %d" posterior.MaximumDepthHits
printfn "Sampling checks passed %O" (posterior.CheckSampling().Passed)

// Explain the first query (age 12, group B) at every joint draw of the six coefficients.
let query = AgeAndGroup.queries.SliceRows(0, 1)
let result = PosteriorShap.Exact(spec, posterior, "beta", AgeAndGroup.reference, query, FormulaShapOutput.Probability)
printfn "Reference mean %.2f%%" (100. * result.SummarizeBaseValue(0).Mean)
printfn "Prediction %.2f%%" (100. * result.SummarizePrediction(0).Mean)

for i in 0 .. result.InputNames.Length - 1 do
    let change = result.SummarizeContribution(0, i, level = 0.95)
    printfn "%s %.2f percentage points" result.InputNames[i] (100. * change.Mean)
    printfn "95%% credible interval [%.2f, %.2f]" (100. * change.Lower) (100. * change.Upper)
    printfn "Probability positive %.1f%%" (100. * change.ProbabilityPositive)

    // Keep the draws in chain order to check the contribution itself.
    let chains =
        Array.init result.Chains (fun chain ->
            Array.init result.Draws (fun draw ->
                let index = ReadOnlySpan<nativeint> [| nativeint chain; nativeint draw; 0n; nativeint i |]
                result.Values[index]))

    let ranks = ChainDiagnostics.EvaluateRanks chains
    let sd = Stats.StandardDeviation<float>(ReadOnlySpan(Array.concat chains))
    let error = sd / sqrt (ChainDiagnostics.EffectiveSampleSize chains)
    printfn "Monte Carlo standard error %.4f percentage points" (100. * error)
    printfn "Rank R-hat %.5f" ranks.RankNormalizedRHat
    printfn "Bulk ESS %.1f" ranks.BulkEffectiveSampleSize
    printfn "Tail ESS %.1f" ranks.TailEffectiveSampleSize

Console.Write(result)
