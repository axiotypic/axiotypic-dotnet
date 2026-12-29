#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Sampling
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content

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

let run (page: ContentWriter) (label: string) (model: CompiledModel) seed warmup draws =
    let starts = [| -2.; -1.5; -0.5; 0. |] |> Array.map (fun x -> [| x; 0.; 0.; 0.; 0. |])
    let options = NutsOptions(seed, Chains = starts.Length, Warmup = warmup, Draws = draws)
    let result = NutsSampler.SampleRecorded(model, options, starts)
    page.WriteHeading(1, page.Options.Format $"Attempt: {label}")
    page.WriteLineFormat $"Seed {seed}, {warmup} warm-up steps and {draws} draws per chain."
    if not result.Succeeded then
        page.WriteLineFormat $"Failed: {(nonNull result.Failure).GetType().Name}"
    else
        let tuning = result.Record.Chains |> Seq.sumBy (fun chain -> (nonNull chain.Warmup).Divergences)
        page.WriteLineFormat $"Warm-up divergences: {tuning}"
        let fit = (nonNull result.Sample).ToPosterior()
        let predictions = model.PredictExpectedResponse fit
        let first = predictions.Quantities |> Seq.find (fun q -> q.Variable.Name = "y")
        let trace = fit.Trace first
        page.WriteLineFormat $"Retained divergences: {fit.Divergences}"
        page.Write trace.Check

        // Inspect the first divergence in each chain, or its first transition if none diverged.
        let retained =
            trace.Rows
            |> Seq.groupBy _.Chain
            |> Seq.map (fun (_, chain) -> chain |> Seq.tryFind _.Diverged |> Option.defaultValue (Seq.head chain))

        page.WriteTable(
            retained,
            ContentColumn("Chain", _.Chain),
            ContentColumn("Draw", _.Draw),
            ContentColumn("Effect", (fun row -> (fit.GetDraw(row.Chain, row.Draw))["effect", 0]), Format = "F5"),
            ContentColumn("Response", _.Value, Format = "F5"),
            ContentColumn("Termination", _.Termination)
        )

        let summary = fit["effect"].Summary(0)
        let precision = if summary.MeetsMeanTolerance 0.03 then "met" else "unmet"
        page.WriteLineFormat $"First effect mean: {summary.Mean:F5}"
        page.WriteLineFormat $"Mean MCSE: {summary.MonteCarloStandardError:F5}"
        page.WriteLineFormat $"Tolerance 0.03 {precision}."

let centered = hierarchy true
let noncentered = hierarchy false

// A log scale of -1000 makes the standard deviation round to zero. Keep this failed start.
let failed = NutsSampler.SampleRecorded(centered, NutsOptions(70UL, Chains = 1), [| [| -1000.; 0.; 0.; 0.; 0. |] |])
let retained = if failed.Succeeded then (nonNull failed.Sample).Options.Draws else 0
do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat
        $"Centered start with seed 70: {failed.Record.Chains[0].Attempts[0].Status}. Retained draws: {retained}."
    run page "centered pilot" centered 71UL 150 400

    // Simplify to a fixed group standard deviation of 0.5. Conditional normal shrinkage is exact here.
    page.WriteLineFormat $"First effect mean with fixed scale: {(observations[0] - 5.) * 0.25 / 4.25:F5}"
    // Integrate the effects out for a separate, local approximation to the log scale.
    let squares = observations |> Array.sumBy (fun x -> (x - 5.) * (x - 5.))
    let mutable mode = -1.
    for _ in 1..6 do
        let t = exp (2. * mode)
        let v = 4. + t
        let slope = -(mode + 1.) - float observations.Length * t / v + squares * t / (v * v)
        let curvature = -1. - 8. * float observations.Length * t / (v * v) + 2. * squares * t * (4. - t) / (v * v * v)
        mode <- mode - slope / curvature

    page.WriteLineFormat $"Laplace approximation without transitions, log scale mean: {mode:F5}"
    run page "noncentered pilot" noncentered 72UL 150 400
    run page "noncentered reporting" noncentered 73UL 500 1500
