// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Program

open System
open Axiotypic.Causal
open Axiotypic.Causal.Bayesian
open Axiotypic.Causal.Modeling
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian

let check condition (message: string) = if not condition then failwith message

let near (expected: float) (actual: float) =
    check (abs (actual - expected) <= 1e-12) ("Expected " + expected.ToString("R") + ", got " + actual.ToString("R"))

let messages (report: ModelCheck) = String.Join(" ", report.Diagnostics |> Seq.map _.Message)

// Numerical integration fixes the answers, and the rule fixes the seed. If a check fails, look for the cause.
// Another seed would hide it. See ReferenceValues/README.md in the tests of Axiotypic.Causal.Bayesian.
let comparison = TutoringStudy.compareTutoring ()
let prior = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let options = NutsOptions(8128UL, Chains = 4, Warmup = 500, Draws = 1000)
let result = comparison.SampleLogistic(prior, options)
Console.WriteLine("Seed " + options.Seed.ToString())

let posterior =
    match result.Posterior with
    | null -> failwith (messages result.Report)
    | fit -> fit

check result.Report.Passed (messages result.Report)
let sampling = posterior.CheckSampling()
check sampling.Passed (sampling.ToString())
check (posterior.Divergences = 0 && posterior.MaximumDepthHits = 0) "Expected no divergences or depth limit hits."

let moment name (chains: float array seq) expected =
    // Two comparisons share a false alarm rate of 0.001. The integration is accurate to 1e-12.
    let chains = Seq.toArray chains
    let draws = Array.concat chains
    let size = ChainDiagnostics.EffectiveSampleSize chains
    let error = sqrt (Stats.Variance<float>(ReadOnlySpan draws) / size + 1e-24)
    let distance = abs (Stats.Mean<float>(ReadOnlySpan draws) - expected) / error
    check (ChainDiagnostics.RankNormalizedRHat chains <= 1.01) ("The chains disagree about the " + name)
    check (distance <= 3.480756404346213) ("The " + name + " is " + distance.ToString("F2") + " standard errors away.")
    Console.WriteLine("The mean " + name + " agrees with numerical integration")

let difference = posterior["difference"]
moment "difference" (difference.ByChain()) 0.12773845577862591
moment "squared difference" (difference.ByChain() |> Seq.map (Array.map (fun x -> x * x))) 0.021459618978003588

// Each draw predicts twice for the same students.
for chain in 0 .. posterior.Chains - 1 do
    for i in 0 .. posterior.Draws - 1 do
        let draw = posterior.GetDraw(chain, i)
        near (draw["treated"] - draw["control"]) draw["difference"]

let change = result.Summary[2]
near (Array.average (difference.Draws())) change.Value
near (difference.Quantile 0.025) (change.Lower.GetValueOrDefault nan)
near (difference.Quantile 0.975) (change.Upper.GetValueOrDefault nan)
check (change.Interval = EffectInterval.Credible) "The difference has a credible interval."
check (change.Target = comparison.Plan.Target) change.Target
Console.WriteLine("Credible interval for " + change.Target)

// A predictor that the check cannot see leaves the model unverified, so nothing is sampled.
let unverified = comparison.SampleLogistic(prior, options, additionalPredictor = Expr.FromDouble 0.)
check (unverified.Report.Result = ModelResult.Unverified) (messages unverified.Report)
check ((Seq.last unverified.Report.Diagnostics).Code = ModelCode.UnverifiedInput) (messages unverified.Report)
check (isNull unverified.Posterior && Seq.isEmpty unverified.Summary) "An unverified model has no draws."
Console.WriteLine "Refused an unverified predictor"
