#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Globalization
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Sampling
open Axiotypic.Statistics.Bayesian.FSharp

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let observations = [| 5.5; 4.5; 5.25; 4.75 |]

let hierarchy centeredForm =
    let model = Model()
    let scale = Functions.Exp(model.Parameter("logScale", Normal(-1., 1.)))
    let sites = Dimension("site", observations.Length)
    let effect =
        if centeredForm then
            model.Parameter("effect", Normal(Expr.FromDouble 0., scale), sites)
        else
            model.Deterministic("effect", scale * model.Parameter("z", Normal(0., 1.), sites))
    let mean = 5. + effect
    model.Observe("y", Normal(mean, Expr.FromDouble 2.), observations)
    model.Compile()

let run label (model: CompiledModel) seed warmup draws =
    let starts = [| -2.; -1.5; -0.5; 0. |] |> Array.map (fun x -> [| x; 0.; 0.; 0.; 0. |])
    let options = NutsOptions(seed, Chains = starts.Length, Warmup = warmup, Draws = draws)
    let result = NutsSampler.SampleRecorded(model, options, starts)
    printfn "Attempt | %s | %d | warm-up %d | draws %d" label seed warmup draws
    if not result.Succeeded then
        printfn "Failed | %s" ((nonNull result.Failure).GetType().Name)
    else
        let tuning = result.Record.Chains |> Seq.sumBy (fun chain -> (nonNull chain.Warmup).Divergences)
        printfn "Warm-up | divergences %d" tuning
        let fit = (nonNull result.Sample).ToPosterior()
        let predictions = model.PredictExpectedResponse fit
        let first = predictions.Quantities |> Seq.find (fun q -> q.Variable.Name = "y")
        let trace = fit.Trace first
        let status = if trace.Check.Passed then "passed" else "failed"
        printfn "Sampling | %s | divergences %d" status fit.Divergences
        for finding in trace.Check.Findings do
            let subject =
                match finding.Quantity with
                | null -> sprintf "chain %d" finding.Chain.Value
                | q -> q.Name
            printfn "Finding | %O | %s" finding.Diagnostic subject
        for missing in trace.Check.Unavailable do
            printfn "Unavailable | %O" missing

        // Inspect the first divergence in each chain, or its first transition if none diverged.
        for _, chain in trace.Rows |> Seq.groupBy _.Chain do
            let row = chain |> Seq.tryFind _.Diverged |> Option.defaultValue (Seq.head chain)
            let effect = (fit.GetDraw(row.Chain, row.Draw))["effect", 0]
            printfn "Retained | %d | %d | %.5f | %.5f | %O" row.Chain row.Draw effect row.Value row.Termination

        let summary = fit["effect"].Summary(0)
        let precision = if summary.MeetsMeanTolerance 0.03 then "met" else "unmet"
        printfn
            "First effect | %.5f | mean MCSE %.5f | tolerance 0.03 %s"
            summary.Mean
            summary.MonteCarloStandardError
            precision

let centered = hierarchy true
let noncentered = hierarchy false

// A log scale of -1000 makes the standard deviation round to zero. Keep this failed start.
let failed = NutsSampler.SampleRecorded(centered, NutsOptions(70UL, Chains = 1), [| [| -1000.; 0.; 0.; 0.; 0. |] |])
let retained = if failed.Succeeded then (nonNull failed.Sample).Options.Draws else 0
printfn "Start | centered | 70 | %O | retained %d" failed.Record.Chains[0].Attempts[0].Status retained

run "centered pilot" centered 71UL 150 400

// Simplify to a fixed group standard deviation of 0.5. Conditional normal shrinkage is exact here.
printfn "Fixed scale | first effect mean %.5f" ((observations[0] - 5.) * 0.25 / 4.25)
// Integrate the effects out for a separate, local approximation to the log scale.
let squares = observations |> Array.sumBy (fun x -> (x - 5.) * (x - 5.))
let mutable mode = -1.
for _ in 1..6 do
    let t = exp (2. * mode)
    let v = 4. + t
    let slope = -(mode + 1.) - float observations.Length * t / v + squares * t / (v * v)
    let curvature = -1. - 8. * float observations.Length * t / (v * v) + 2. * squares * t * (4. - t) / (v * v * v)
    mode <- mode - slope / curvature

printfn "Laplace approximation | log scale mean %.5f | no transitions" mode
run "noncentered pilot" noncentered 72UL 150 400
run "noncentered reporting" noncentered 73UL 500 1500
