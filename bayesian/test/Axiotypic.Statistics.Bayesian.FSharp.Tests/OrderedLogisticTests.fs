// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.OrderedLogisticTests

open System
open Xunit
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

let private token () = TestContext.Current.CancellationToken

// The data and the model of the guide Likelihoods.md.
let private labels = [| "never"; "sometimes"; "often" |]
let private onOldRota = [| "often"; "sometimes"; "often"; "often"; "sometimes" |]
let private onNewRota = [| "sometimes"; "never"; "sometimes"; "often"; "never" |]
let private tired = OrderedAnswers(labels, ReadOnlySpan<string>(Array.append onOldRota onNewRota))
let private newRota = [| 0.; 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1.; 1. |]

let private rota () =
    let model = Model()
    let change = model.Parameter("change", Normal(0., 1.))
    let cuts = model.Thresholds("cuts", labels, first = Normal(-1., 1.5), gaps = HalfNormal(2.))
    let predictor = change * newRota
    model.Observe("tired", OrderedLogistic(predictor, cuts), tired)
    let next = change * [| 0.; 1. |]
    model.Outcome("next", OrderedLogistic(next, cuts), 2)
    model

[<Fact>]
let ``The example of graded answers matches the integrated posterior`` () =
    // ReferenceValues/ordered_logistic.py gives these averages by numerical integration. The seed was fixed before the
    // first comparison.
    let model = rota ()
    let options = NutsOptions(1448UL, Chains = 4, Warmup = 1000, Draws = 5000)
    let fit = model.Sample(options, cancellationToken = token ())
    Assert.Equal(0, fit.Divergences)
    let chance = model.PredictExpectedResponse(fit, token ())["next"]
    Assert.Equal(6, chance.Length)
    let expected =
        [
            fit["change"].ByChain(), -0.7294700234739134
            fit["cuts"].ByChain 0, -1.6611173346093835
            fit["cuts"].ByChain 1, 0.14167384131029817
            chance.ByChain 2, 0.4684565906412328
            chance.ByChain 5, 0.3168912101051125
        ]
    for chains, value in expected do
        let draws = Array.concat chains
        let size = ChainDiagnostics.EffectiveSampleSize chains
        let error = Stats.StandardDeviation<float>(ReadOnlySpan<float> draws) / sqrt size
        Assert.True(size > 2000.)
        Assert.InRange((Stats.Mean<float>(ReadOnlySpan<float> draws) - value) / error, -4., 4.)

    // A simulated answer is a position in the labels.
    let next = model.Simulate(fit, 5UL, token ())["next"]
    let simulated = next.Draws 1
    let often = simulated |> Seq.filter (fun position -> labels[int position] = "often") |> Seq.length
    Assert.Equal(0.3168912101051125, float often / float simulated.Length, 0.02)

[<Fact>]
let ``A model program declares the same thresholds and answers`` () =
    let program =
        bayes {
            let! change = parameter "change" (Normal(0., 1.))
            let! cuts =
                Step.ofFunc (
                    Func<ModelScope, ThresholdsExpr>(fun scope ->
                        scope.Thresholds("cuts", labels, Normal(-1., 1.5), HalfNormal(2.)))
                )
            let predictor = change * newRota
            do!
                Step.ofFunc (
                    Func<ModelScope, unit>(fun scope -> scope.Observe("tired", OrderedLogistic(predictor, cuts), tired))
                )
        }
        |> build

    let position = [| 0.4; -0.9; 0.2 |]
    let expectedValue, expectedSlopes = evaluate (rota ()) position
    let value, slopes = evaluate program position
    Assert.Equal(expectedValue, value)
    Assert.True((expectedSlopes = slopes))

[<Fact>]
let ``Each question has its own thresholds and each person one effect`` () =
    let people =
        GroupIndex.Create(Series.Create([| "Ann"; "Ann"; "Ben"; "Ben" |], name = "person"), levels = [| "Ann"; "Ben" |])
    let questions =
        GroupIndex.Create(
            Series.Create([| "sleep"; "mood"; "sleep"; "mood" |], name = "question"),
            levels = [| "sleep"; "mood" |]
        )
    let model = Model()
    let effect = model.ParameterBy("effect", Normal(0., 1.), people)
    let cuts = model.Thresholds("cuts", labels, Normal(-1., 1.5), HalfNormal(2.), questions)
    let answers = OrderedAnswers(labels, ReadOnlySpan<string>([| "never"; "often"; "sometimes"; "never" |]))
    let predictor = effect[people]
    model.Observe("answer", OrderedLogistic(predictor, cuts[questions]), answers)

    // The definition, with a threshold on each side of an answer. The gaps are exp 0.5 and exp -0.5.
    let logistic x = 1. / (1. + exp -x)
    let sleep, mood = [| -0.3; -0.3 + exp 0.5 |], [| 0.7; 0.7 + exp -0.5 |]
    let likelihood =
        log (logistic (sleep[0] - 0.2))
        + log (1. - logistic (mood[1] - 0.2))
        + log (logistic (sleep[1] + 1.1) - logistic (sleep[0] + 1.1))
        + log (logistic (mood[0] + 1.1))
    let withoutData = Model()
    let effects = withoutData.ParameterBy("effect", Normal(0., 1.), people)
    withoutData.Thresholds("cuts", labels, Normal(-1., 1.5), HalfNormal(2.), questions) |> ignore
    Assert.Equal(2, effects.Length)
    let position = [| 0.2; -1.1; -0.3; 0.7; 0.5; -0.5 |]
    Assert.Equal(likelihood, fst (evaluate model position) - fst (evaluate withoutData position), 1e-12)

[<Fact>]
let ``An unknown answer and labels in another order are errors`` () =
    let read (labels: string array) (answers: string array) = OrderedAnswers(labels, ReadOnlySpan<string>(answers))
    let unknown = Assert.Throws<ArgumentException>(fun () -> read labels [| "often"; "daily" |] |> ignore)
    Assert.Contains("'daily' at row 1", unknown.Message)
    let model = Model()
    let cuts = model.Thresholds("cuts", labels, Normal(0., 1.), HalfNormal(1.))
    let reversed = read (Array.rev labels) [| "often" |]
    let error = Assert.Throws<ArgumentException>(fun () -> model.Observe("y", OrderedLogistic(0., cuts), reversed))
    Assert.Contains("same order", error.Message)
