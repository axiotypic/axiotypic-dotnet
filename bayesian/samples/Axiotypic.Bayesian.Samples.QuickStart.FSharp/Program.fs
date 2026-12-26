// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How much do success rates differ between groups, and what is each group's rate?
//
// A small group's own rate is a noisy estimate. This model also learns how far groups vary, and uses that to pull
// each estimate toward the average: a long way for small groups, hardly at all for large ones.

open System
open System.IO
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Axiotypic.Modeling

let trials = [| 12; 45; 8; 110; 30; 22; 64; 5 |]
let successes = [| 3; 21; 1; 62; 9; 14; 25; 4 |]

let model =
    bayes {
        // The average is on the log odds scale, where 0 means a rate of one half. The spread says how far groups vary.
        let! average = parameter "average" (Normal(0., 1.5))
        let! spread = parameter "spread" (HalfNormal 1.)

        // Each group gets a standard normal deviation. Multiplying by the shared spread gives its effect on the log
        // odds. The sampler finds this form easier than a prior on the effect itself when the spread is small.
        let! deviation = parameterOn "deviation" (Dimension("group", trials.Length)) (Normal(0., 1.))
        let! rate = deterministic "rate" (Functions.Logistic(average + spread * deviation))
        let counts = Response.Binomial(ReadOnlySpan<int> successes, ReadOnlySpan<int> trials)
        do! observeSuccesses "successes" (BinomialLikelihood.FromProbability rate) counts
    }
    |> build

// A new group has no data, so its deviation comes from the prior. Each draw pairs a new deviation with the average and
// the spread of one draw from the fit. The result covers both what the fit does not know and how groups differ.
let predictNewGroup (fit: Posterior) =
    let next = fit.BeginUpdate()
    let deviation = next.Parameter("newDeviation", Normal(0., 1.))
    let logOdds = next.Fitted "average" + next.Fitted "spread" * deviation
    next.Deterministic("newRate", Functions.Logistic logOdds) |> ignore
    next.Update()

let rows (draws: DrawSet) = List.ofSeq (draws.Summary())

// A higher target acceptance makes the sampler take smaller steps, which can prevent divergences.
let fit = model.Sample(NutsOptions(1UL, Chains = 4, Warmup = 1000, Draws = 1000, TargetAcceptance = 0.95))

let prediction = predictNewGroup fit

// R-hat compares the chains, and should be close to 1. Draws from an update have none.
printfn "variable           mean       sd       5%%      95%%      ess   r-hat"

for row in rows fit @ [ prediction["newRate"].Summary() ] do
    printfn
        "%-14s %8.4f %8.4f %8.4f %8.4f %8.0f %7.3f"
        row.Name
        row.Mean
        row.StandardDeviation
        row.Lower
        row.Upper
        row.EffectiveSampleSize
        row.RHat

printfn $"{fit.Chains} chains of {fit.Draws} draws, {fit.Divergences} divergences"

// Read back the saved draws without fitting again. Close and remove the example file even if loading fails.
let loaded =
    let path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())
    use file =
        new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose)
    fit.Save file
    file.Position <- 0L
    ParameterDraws.Load<Posterior> file

let same = rows loaded = rows fit && rows (predictNewGroup loaded) = rows prediction
printfn $"Same answers from the saved file: {same}"
