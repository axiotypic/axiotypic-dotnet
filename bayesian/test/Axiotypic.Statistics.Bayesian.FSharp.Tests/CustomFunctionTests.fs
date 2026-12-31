// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.CustomFunctionTests

open System
open System.Numerics.Tensors
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

let private token () = TestContext.Current.CancellationToken

let private weights = [| 0.1; 0.4; 0.3; 0.2 |]

/// Births: finds the c that solves w[0] logistic(c + o[0]) + w[1] logistic(c + o[1]) + ... = rate. Leaves the derivative
/// of the sum with respect to each offset in the terms.
let private solve (inputs: FunctionInputs) (result: Span<float>) (terms: Span<float>) =
    let rate = inputs[0][0]
    let offsets = inputs[1]
    let logOdds = Math.Log(rate / (1. - rate))
    let mutable low = logOdds - TensorPrimitives.Max offsets
    let mutable high = logOdds - TensorPrimitives.Min offsets
    let mutable c = (low + high) / 2.
    let mutable remaining = 100
    result[0] <- nan

    while remaining > 0 do
        let mutable excess = -rate

        for i in 0 .. offsets.Length - 1 do
            let p = 1. / (1. + Math.Exp(-(c + offsets[i])))
            excess <- excess + weights[i] * p
            terms[i] <- weights[i] * p * (1. - p)

        if excess > 0. then high <- c else low <- c
        let newton = c - excess / TensorPrimitives.Sum(Span.op_Implicit terms: ReadOnlySpan<float>)

        let next = if newton >= low && newton <= high then newton else (low + high) / 2.

        if abs (next - c) <= 1e-14 * max 1. (abs next) then
            result[0] <- next
            remaining <- 0

        c <- next
        remaining <- remaining - 1

let private intercept (sign: float) (rate: Expr) (offsets: Expr) =
    Custom(
        "intercept",
        [| rate; offsets |],
        1,
        (fun inputs result terms -> solve inputs result terms),
        (fun _ _ slopes derivatives terms ->
            let slope = slopes[0] / TensorPrimitives.Sum(Span.op_Implicit terms: ReadOnlySpan<float>)
            let forRate = derivatives[0]
            let forOffsets = derivatives[1]
            forRate[0] <- forRate[0] + slope

            for i in 0 .. terms.Length - 1 do
                forOffsets[i] <- forOffsets[i] - sign * slope * terms[i]),
        workspaceLength = weights.Length
    )

[<Theory>]
[<InlineData(0.0001)>]
[<InlineData(0.3)>]
[<InlineData(0.9)>]
let ``Equal offsets give the exact intercept and derivatives`` (rate: float) =
    let model = Model()
    let t = model.FreeParameter "t"
    let offset = model.FreeParameter "offset"
    model.AddLogDensity(intercept 1. t (offset + Expr.Constant(Array.zeroCreate<float> 4)))
    let density, gradient = evaluate model [| rate; -0.5 |]
    Assert.Equal(Math.Log(rate / (1. - rate)) + 0.5, density, 1e-10)
    Assert.Equal(1. / (rate * (1. - rate)), gradient[0], 1e-10)
    Assert.Equal(-1., gradient[1], 1e-10)

[<Fact>]
let ``A model program checks, samples and predicts with a function`` () =
    let births sign =
        bayes {
            let! rate = parameter "rate" (Beta(2., 8.))
            let! offsets = parameterOn "offsets" (Dimension("group", 4)) (Normal(0., 1.))
            let! c = deterministic "intercept" (intercept sign rate offsets)

            do!
                observeSuccesses
                    "births"
                    (Binomial(Logistic(c + offsets)))
                    (Response.Binomial([| 3; 6; 9; 4 |], [| 40; 30; 50; 10 |]))
        }
        |> build

    let model = births 1.
    let check = model.CheckDerivatives(20, 1UL, token ())
    Assert.True(check.Passed, string check)

    let wrong = (births -1.).CheckDerivatives(20, 1UL, token ())
    Assert.Equal<bool>([ true; false ], wrong.Comparisons |> Seq.map _.Passed)

    let fit = model.Sample(NutsOptions(3UL, Chains = 1, Warmup = 100, Draws = 50), cancellationToken = token ())

    // The solution gives the rate of each draw back.
    let expected = model.PredictExpectedResponse(fit, token ()).["births"]
    let trials = [| 40.; 30.; 50.; 10. |]

    for draw in 0 .. fit.Draws - 1 do
        let total = Seq.sum (seq { for i in 0..3 -> weights[i] * expected.Draws(i)[draw] / trials[i] })

        Assert.Equal(fit["rate"].Draws()[draw], total, 1e-12)
