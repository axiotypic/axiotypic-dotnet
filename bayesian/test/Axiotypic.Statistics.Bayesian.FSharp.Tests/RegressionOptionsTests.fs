// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.RegressionOptionsTests

open System
open Axiotypic.Statistics.Modeling
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

let private design = DesignMatrixBuilder().Intercept().Continuous<float>("x", ReadOnlySpan [| -1.; 0.; 1. |]).Build()
let private hits = RegressionSpec(design, Response.Binomial(ReadOnlySpan [| 1; 2; 3 |], 5), Link.Logit)
let private readings = RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 0.; 1.; 2. |]), Link.Identity)
let private events = RegressionSpec(design, Response.Poisson(ReadOnlySpan [| 1; 2; 3 |]), Link.Log)
let private trials = [| 10; 20; 30 |]

let private declare (observe: Model -> CoefficientExpr -> unit) (outcome: Model -> CoefficientExpr -> unit) =
    let model = Model()
    let beta = model.Coefficients("beta", design.Schema, Normal(0., 1.))
    observe model beta
    outcome model beta
    model

// The density and its slope, then the expected and simulated responses of every row.
let private results (model: Model) =
    let draws = model.SamplePrior(20, 3UL)
    let rows (predictions: Predictions) =
        [
            for name in [ "y"; "next" ] do
                for row in 0..2 -> predictions[name].Draws(row)
        ]
    evaluate model [| 0.25; 0.5 |], rows (model.PredictExpectedResponse draws), rows (model.Simulate(draws, 4UL))

let private same expected actual = Assert.Equal(results expected, results actual)

[<Fact>]
let ``omitted, named and null arguments keep their meaning beside the options`` () =
    let reference =
        declare
            (fun model beta -> model.ObserveWithOptions("y", hits, beta, RegressionObservationOptions()))
            (fun model beta ->
                model.OutcomeWithOptions("next", hits, design, beta, RegressionOutcomeOptions(Trials = trials)))
    let observe = fun (model: Model) beta -> model.Observe("y", hits, beta)
    let outcome = fun (model: Model) beta -> model.Outcome("next", hits, design, beta, trials = ReadOnlySpan trials)
    let noScale = Unchecked.defaultof<Expr>
    for observation in
        [
            observe
            fun model beta -> model.Observe("y", hits, beta, null)
            fun model beta -> model.Observe("y", hits, beta, noScale, null, null)
            fun model beta -> model.Observe("y", hits, beta, standardDeviation = null, varying = [||])
            fun model beta -> model.Root.Observe("y", hits, beta, null)
        ] do
        same reference (declare observation outcome)
    for prediction in
        [
            outcome
            fun model beta -> model.Outcome("next", hits, design, beta, null, ReadOnlySpan trials)
            fun model beta -> model.Outcome("next", hits, design, beta, null, ReadOnlySpan trials, null, null, null)
            fun model beta -> model.Root.Outcome("next", hits, design, beta, null, ReadOnlySpan trials)
        ] do
        same reference (declare observe prediction)

    // A Poisson prediction needs no options, so a single null is a complete call.
    let counts (model: Model) beta = model.Observe("y", events, beta)
    let plain =
        declare counts (fun model beta ->
            model.OutcomeWithOptions("next", events, design, beta, RegressionOutcomeOptions()))
    same plain (declare counts (fun model beta -> model.Outcome("next", events, design, beta)))
    same plain (declare counts (fun model beta -> model.Outcome("next", events, design, beta, null)))

[<Fact>]
let ``the F# records, the core options and the named arguments give the same model`` () =
    let sd = Expr.FromDouble 1.5
    let shift = Expr.FromDouble 0.25
    let named =
        declare
            (fun model beta -> model.Observe("y", readings, beta, standardDeviation = sd, additionalPredictor = shift))
            (fun model beta ->
                model.Outcome("next", readings, design, beta, standardDeviation = sd, additionalPredictor = shift))
    let core =
        declare
            (fun model beta ->
                let options = RegressionObservationOptions(StandardDeviation = sd, AdditionalPredictor = shift)
                model.ObserveWithOptions("y", readings, beta, options))
            (fun model beta ->
                let options = RegressionOutcomeOptions(StandardDeviation = sd, AdditionalPredictor = shift)
                model.OutcomeWithOptions("next", readings, design, beta, options))
    let records =
        bayes {
            let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
            do!
                observeWith
                    "y"
                    readings
                    beta
                    { ObservationOptions.Default with StandardDeviation = Some sd; AdditionalPredictor = Some shift }
            do!
                outcome
                    "next"
                    readings
                    design
                    beta
                    { OutcomeOptions.Default with StandardDeviation = Some sd; AdditionalPredictor = Some shift }
        }
        |> build
    same named core
    same named records

[<Fact>]
let ``the outcome step copies the trials and names a setting that does not fit`` () =
    let program (options: OutcomeOptions) change =
        bayes {
            let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
            do! observe "y" hits beta
            let step = outcome "next" hits design beta options
            change ()
            do! step
        }
        |> build
    let expected = program { OutcomeOptions.Default with Trials = trials } ignore
    let changing = Array.copy trials
    same expected (program { OutcomeOptions.Default with Trials = changing } (fun () -> Array.Clear changing))

    let refuses name options =
        Assert.Throws<ArgumentException>(name, (fun () -> program options ignore |> ignore)) |> ignore
    refuses "options.Trials" OutcomeOptions.Default
    refuses
        "options.StandardDeviation"
        { OutcomeOptions.Default with Trials = trials; StandardDeviation = Some(Expr.FromDouble 1.) }
    let offset = Offset.Fixed(ReadOnlySpan [| 1.; 2.; 3. |])
    refuses "options.Offset" { OutcomeOptions.Default with Trials = trials; Offset = Some offset }

[<Fact>]
let ``an update takes its own options`` () =
    let model = Model()
    model.Coefficients("beta", design.Schema, Normal(0., 1.)) |> ignore
    let draws = model.SamplePrior(20, 3UL)
    let shift = Expr.FromDouble 0.25
    let results declare =
        let update = draws.BeginUpdate()
        declare update (update.FittedCoefficients "beta")
        update.RetainAll()
        let updated = update.Update(seed = 5UL)
        let means = update.PredictExpectedResponse(updated)["next"]
        updated.Weights(), [ for row in 0..2 -> means.Draws(row) ]
    let named =
        results (fun update beta ->
            update.Observe("y", hits, beta, additionalPredictor = shift)
            update.Outcome("next", hits, design, beta, trials = ReadOnlySpan trials, additionalPredictor = shift))
    let options =
        results (fun update beta ->
            let observed = RegressionUpdateObservationOptions(AdditionalPredictor = shift)
            update.ObserveWithOptions("y", hits, beta, observed)
            let future = RegressionUpdateOutcomeOptions(Trials = trials, AdditionalPredictor = shift)
            update.OutcomeWithOptions("next", hits, design, beta, future))
    Assert.Equal(named, options)
