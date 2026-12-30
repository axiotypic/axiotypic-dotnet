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
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.MachineLearning.Bayesian
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics

// Each of the nine training rows counts successes in ten trials. AgeAndGroup.spec centers age
// at 10 and uses group A as the comparison category. Reuse this bound formula so the coefficient
// block and the explanation use the same design columns in the same order.
let spec = AgeAndGroup.spec
let model = Model()
// Each of the six coefficients has a normal prior with mean zero and standard deviation two.
// Each draw keeps the intercept and age slope in A together with the differences in intercept
// and slope for B and C. There are six coefficients but only two inputs to explain.
let prior = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let beta = model.Coefficients("beta", spec.Design.Schema, prior)
model.Observe("hits", spec, beta)
// Each chain adapts during warmup. The four chains then contribute 1,000 draws each.
let posterior = model.Sample(NutsOptions(42UL, Chains = 4, Warmup = 500, Draws = 1000))

// The first query is age 12 in B. Within each draw, average the nine reference probabilities,
// then calculate how much age and group add to that average. The two changes add up to the gap
// between the query probability and the reference mean. All probabilities refer to one trial.
let query = AgeAndGroup.queries.SliceRows(0, 1)
let result = PosteriorShap.Exact(spec, posterior, "beta", AgeAndGroup.reference, query, PredictionScale.Probability)

let summarize i =
    // A change of 0.04 adds four percentage points. ProbabilityPositive measures how often the
    // change is above zero, regardless of size. This fit gives every draw the same weight.
    let change = result.SummarizeContribution(0, i, level = 0.95)

    // Keep each chain in draw order so the diagnostics can detect dependence between successive draws.
    // The four indices select chain, draw, query and input. The suffix in 0n makes the query
    // index a native integer. The input index i selects result.InputNames[i] in formula order.
    let chains =
        Array.init result.Chains (fun chain ->
            Array.init result.Draws (fun draw ->
                let index = ReadOnlySpan<nativeint> [| nativeint chain; nativeint draw; 0n; nativeint i |]
                result.Values[index]))

    // Effective sample size estimates how many independent draws would give similar precision.
    // Dividing the standard deviation by the square root of that size estimates the sampling
    // error in the mean. The credible interval above describes uncertainty in the contribution.
    let ranks = ChainDiagnostics.EvaluateRanks chains
    let sd = Stats.StandardDeviation<float>(ReadOnlySpan(Array.concat chains))
    let error = sd / sqrt (ChainDiagnostics.EffectiveSampleSize chains)
    {|
        Input = result.InputNames[i]
        Mean = 100. * change.Mean
        Lower = 100. * change.Lower
        Upper = 100. * change.Upper
        Positive = 100. * change.ProbabilityPositive
        Error = 100. * error
        Ranks = ranks
    |}

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat
        $"There were {posterior.Divergences} divergences and {posterior.MaximumDepthHits} hits on the depth limit."
    page.Write(posterior.CheckSampling())
    page.WriteLineFormat $"The reference mean is {100. * result.SummarizeBaseValue(0).Mean:F2}%%."
    page.WriteLineFormat $"The prediction is {100. * result.SummarizePrediction(0).Mean:F2}%%."
    page.WriteTable(
        Seq.init result.InputNames.Length summarize,
        ContentColumn("Input", _.Input),
        ContentColumn("Mean", _.Mean, Format = "F2"),
        ContentColumn("Lower", _.Lower, Format = "F2"),
        ContentColumn("Upper", _.Upper, Format = "F2"),
        ContentColumn("Positive (%)", _.Positive, Format = "F1"),
        ContentColumn("MCSE", _.Error, Format = "F4"),
        ContentColumn("Rank R-hat", _.Ranks.RankNormalizedRHat, Format = "F5"),
        ContentColumn("Bulk ESS", _.Ranks.BulkEffectiveSampleSize, Format = "F1"),
        ContentColumn("Tail ESS", _.Ranks.TailEffectiveSampleSize, Format = "F1")
    )
    page.WriteLine "Mean, Lower, Upper and MCSE are in percentage points."
    page.WriteLine
        "Lower and Upper are the limits of the central 95% credible interval. Positive is the share of draws above zero."
    page.WriteLine "MCSE is the Monte Carlo standard error of the mean. ESS is the effective sample size."
    // The last table ranks mean absolute changes in probability units. The signed means above
    // are in percentage points, so multiply a magnitude in this table by 100 to compare sizes.
    page.Write result
