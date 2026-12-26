// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.CurveTests

open System
open Xunit
open Axiotypic.Numerics.GaussianProcesses
open Axiotypic.Modeling
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open type Axiotypic.Modeling.Formulas.SeriesFormula

let private basis = HilbertSpaceBasis(center = 1., halfWidth = 4., count = 9)
let private counts = Response.Binomial([| 1; 4; 2; 6 |], 8)

[<Fact>]
let ``A program declares the same curve as the shared graph`` () =
    let inputs = [| 2.; 0.; 2.; -1. |]

    let program =
        bayes {
            let! length = parameter "length" (LogNormal(0., 0.5))
            let! sd = parameter "sd" (HalfNormal 1.)
            let! trend = scope "clinic" (approximateGaussianProcess "trend" inputs basis (CurvePrior(length, sd * sd)))
            do! observeSuccesses "y" (new Binomial(Functions.Logistic trend.Values)) counts
            let! _ = deterministic "next" (trend.At [| 0.; 3. |])
            return ()
        }

    let model = Model()
    let length = model.Parameter("length", LogNormal(0., 0.5))
    let sd = model.Parameter("sd", HalfNormal(1.))
    let trend =
        model
            .Scope("clinic")
            .ApproximateGaussianProcess("trend", inputs, basis, lengthScale = length, variance = sd * sd)
    model.Observe("y", new Binomial(Functions.Logistic trend.Values), counts)
    model.Deterministic("next", trend.At [| 0.; 3. |]) |> ignore

    let evaluate (model: Model) =
        let graph = model.Compile()
        let gradient = Array.zeroCreate<float> graph.CoordinateCount
        let position = Array.init graph.CoordinateCount (fun i -> 0.1 * float (i - 4))
        graph.Evaluate(ReadOnlySpan<float>(position), Span<float>(gradient)), gradient

    let built = build program
    Assert.Equal(evaluate model, evaluate built)
    let expected = model.SamplePrior(5, 3UL)
    let actual = built.SamplePrior(5, 3UL)
    Assert.Equal<float>(expected["next"].Draws(1), actual["next"].Draws(1))
    Assert.Same(basis, (nonNull actual["clinic.trend.coefficients"].Dimension).Basis)

[<Fact>]
let ``A program refuses an input outside the interval`` () =
    let program =
        bayes {
            let! _ = approximateGaussianProcess "trend" [| 5.5 |] basis (CurvePrior(Expr.Constant 1., Expr.Constant 1.))
            return ()
        }

    Assert.Throws<ArgumentOutOfRangeException>(fun () -> build program |> ignore) |> ignore

[<Fact>]
let ``An approximate curve refuses the settings that it cannot use`` () =
    let one = Expr.Constant 1.
    let declare prior = approximateGaussianProcess "trend" [| 0.; 1. |] basis prior

    for prior, word in
        [
            CurvePrior(one, one, mean = one), "mean"
            CurvePrior(one, one, kernel = GaussianProcessKernel.Matern32), "kernel"
            CurvePrior(one, one, jitter = 1e-6), "jitter"
            CurvePrior(one, one, jitter = nan), "jitter"
        ] do
        let error = Assert.Throws<ArgumentException>("prior", (fun () -> declare prior |> ignore))
        Assert.Contains(word, error.Message)

    // The values that it does use can be given by name.
    let same = CurvePrior(one, one, kernel = GaussianProcessKernel.SquaredExponential, jitter = 0.)
    Assert.Equal(2, (Step.toFunc (declare same)).Invoke(Model().Root).Values.Length)

[<Fact>]
let ``A step keeps its own copy of the inputs`` () =
    let inputs = [| 2.; 0. |]
    let step = approximateGaussianProcess "trend" inputs basis (CurvePrior(Expr.Constant 1., Expr.Constant 1.))
    inputs[0] <- 100.
    let model = Model()
    Assert.Equal(2, (Step.toFunc step).Invoke(model.Root).Values.Length)

[<Fact>]
let ``Draws rebuild a curve for a prediction and an update`` () =
    let program =
        bayes {
            let prior = CurvePrior(lengthScale = Expr.Constant 1.5, variance = Expr.Constant 1.)
            let! trend = approximateGaussianProcess "trend" [| 0.; 2.; 0. |] basis prior
            let! _ = deterministic "values" trend.Values
            return ()
        }

    let draws = (build program).SamplePrior(40, 6UL)
    let predicted = draws.PredictCurve("trend", [| 0.; 2.; 0. |])
    let days = [| 0; 2; 0 |]
    let converted = draws.PredictCurve("trend", ReadOnlySpan days)
    let next = draws.BeginUpdate()
    next.RetainAll()
    let curve = next.FittedCurve("trend", [| 0.; 2.; 0. |])
    next.Deterministic("rebuilt", curve.Values) |> ignore
    next.Observe("y", Normal(curve.Values, Expr.Constant 2.), [| 0.5; 1.; 0.2 |])
    let updated = next.Update()

    for i in 0..2 do
        let expected = draws["values"].Draws(i)
        Assert.Equal<float>(expected, predicted["trend"].Draws(i))
        Assert.Equal<float>(expected, converted["trend"].Draws(i))
        Assert.Equal<float>(expected, updated["rebuilt"].Draws(i))

    Assert.Throws<ArgumentOutOfRangeException>(fun () -> draws.PredictCurve("trend", [| 5.1 |]) |> ignore) |> ignore
