// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ExactCountTests

open System
open Xunit
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

let private token () = TestContext.Current.CancellationToken
let private options = NutsOptions(71UL, Chains = 1, Warmup = 60, Draws = 80)

/// The failures before the first success, with the success probability 1 / (1 + mean).
let private geometric (mean: Expr) =
    CustomCountDistribution(
        "Geometric",
        [| mean |],
        (fun counts p -> Expr.Constant<int>(counts.Counts) * Log(p[0] / (1. + p[0])) - Log(1. + p[0])),
        draw = (fun p rng -> PoissonDistribution(GammaDistribution(1., 1. / p[0]).Sample rng).Sample rng),
        mean = mean
    )

let private create name (mean: Expr) : CountDistribution =
    match name with
    | "Poisson" -> Poisson mean
    | "NegativeBinomial" -> NegativeBinomial(mean, 2.)
    | _ -> geometric mean

// The C# tests derive these products of three probabilities at a mean of 3.
[<Theory>]
[<InlineData("Poisson", 13.5, -9.)>]
[<InlineData("NegativeBinomial", 0.005308416, 0.)>]
[<InlineData("Geometric", 0.006591796875, 0.)>]
let ``An array of counts matches a hand calculation and a response`` (name: string) (product: float) (factor: float) =
    let counts = [| 0; 1; 2 |]
    let free =
        bayes {
            let! mean = freeParameter "mean"
            do! observeExactCounts "events" (create name mean) counts
        }
        |> build
    Assert.Equal(log product + factor, fst (evaluate free [| 3. |]), 1e-12)

    let make observe =
        bayes {
            let! mean = parameter "mean" (gamma 2. 1.)
            do! scope "desk" (observe (create name mean))
        }
        |> build

    let check (model: Model) =
        let fit = model.Sample(options, cancellationToken = token ())
        let rows = model.LogLikelihood(fit, "desk.events", token ())
        let simulated = model.Simulate(fit, 72UL, token ()).["desk.events"]
        let means = model.PredictExpectedResponse(fit, token ()).["desk.events"]
        Assert.Equal<float>(fit["mean"].Draws(), means.Draws 2)
        {| Fit = fit["mean"].Draws(); Name = rows.Distribution; Simulated = simulated.Draws 2 |}, rows.Loo(token ())

    let actual, score = check (make (fun law -> observeExactCounts "events" law counts))
    let expected, reference = check (make (fun law -> observeCounts "events" law (Response.Poisson counts)))
    Assert.Equal(name, actual.Name)
    Assert.True((expected = actual))
    Assert.Equal(0., ModelComparison.Compare(reference, score).ElpdDifference)

[<Fact>]
let ``The methods of a model, a scope and an update take an array`` () =
    // The compiler converts a named array to a span. An array written inside the call needs ReadOnlySpan.
    let counts = [| 3; 0; 4 |]
    let more = [| 2; 0 |]
    let model = Model()
    let mean = model.Parameter("mean", Gamma(2., 1.))
    model.ObserveCounts("events", NegativeBinomial(mean, 2.), counts)
    model.Scope("desk").ObserveCounts("events", Poisson mean, ReadOnlySpan [| 1 |])
    let fit = model.Sample(options, cancellationToken = token ())
    let batch = fit.BeginUpdate()
    batch.ObserveCounts(name = "more", distribution = geometric (batch.Retain "mean"), counts = more)
    let updated = batch.Update(cancellationToken = token ())
    Assert.Equal<float>(fit["mean"].Draws(), batch.PredictExpectedResponse(updated, token ()).["more"].Draws 1)

[<Fact>]
let ``Empty and negative counts are refused when the model is built`` () =
    let refused counts =
        let step = observeExactCounts "events" (NegativeBinomial(3., 2.)) counts
        Func<obj>(fun () -> build step)
    Assert.Throws<ArgumentOutOfRangeException>("counts", refused [||]) |> ignore
    let error = Assert.Throws<ArgumentException>("counts", refused [| 2; -1 |])
    Assert.Contains("row 1", error.Message)

[<Theory>]
[<InlineData("Poisson")>]
[<InlineData("NegativeBinomial")>]
[<InlineData("Geometric")>]
let ``A step copies its counts when created`` (name: string) =
    let make counts =
        let law = create name (Expr.FromDouble 3.)
        observeExactCounts "events" law counts

    let counts = [| 0; 1; 2 |]
    let step = make counts
    Array.fill counts 0 counts.Length 50
    let density step =
        let model =
            bayes {
                // A model needs a parameter. At zero it adds nothing to the density.
                let! x = freeParameter "x"
                do! addLogDensity x
                do! step
            }
            |> build
        evaluate model [| 0. |] |> fst
    Assert.Equal(density (make [| 0; 1; 2 |]), density step)
