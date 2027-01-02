// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.CurveTests

open System
open Xunit
open Axiotypic.Statistics.GaussianProcesses
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let private basis = HilbertSpaceBasis(center = 1., halfWidth = 4., count = 9)
let private counts = Response.Binomial([| 1; 4; 2; 6 |], 8)

[<Fact>]
let ``A program declares the same curve as the shared graph`` () =
    let inputs = [| 2.; 0.; 2.; -1. |]

    let program =
        bayes {
            let logLength = log 4.
            let! length = parameter "length" (LogNormal(logLength, 0.25))
            let! sd = parameter "sd" (HalfNormal 1.)
            let! trend = scope "clinic" (approximateGaussianProcess "trend" inputs basis length (sd * sd))
            do! observeSuccesses "y" (new Binomial(Functions.Logistic trend.Values)) counts
            let! _ = deterministic "next" (trend.At [| 0.; 3. |])
            return ()
        }

    let model = Model()
    let length = model.Parameter("length", LogNormal(Expr.FromDouble(log 4.), 0.25))
    let sd = model.Parameter("sd", HalfNormal(1.))
    let trend =
        model
            .Scope("clinic")
            .ApproximateGaussianProcess("trend", inputs, basis, lengthScale = length, variance = sd * sd)
    model.Observe("y", new Binomial(Functions.Logistic trend.Values), counts)
    model.Deterministic("next", trend.At [| 0.; 3. |]) |> ignore

    let built = build program
    let position = Array.init (model.Compile().CoordinateCount) (fun i -> 0.1 * float (i - 4))
    Assert.Equal(evaluate model position, evaluate built position)
    let expected = model.SamplePrior(5, 3UL)
    let actual = built.SamplePrior(5, 3UL)
    Assert.Equal<float>(expected["next"].Draws(1), actual["next"].Draws(1))
    Assert.Same(basis, (nonNull actual["clinic.trend.coefficients"].Dimension).Basis)

[<Fact>]
let ``A program refuses an input outside the interval`` () =
    let program =
        bayes {
            let! _ = approximateGaussianProcess "trend" [| 5.5 |] basis (Expr.Constant 1.) (Expr.Constant 1.)
            return ()
        }

    Assert.Throws<ArgumentOutOfRangeException>(fun () -> build program |> ignore) |> ignore

[<Fact>]
let ``A step keeps its own copy of the inputs`` () =
    let inputs = [| 2.; 0. |]
    let step = approximateGaussianProcess "trend" inputs basis (Expr.Constant 1.) (Expr.Constant 1.)
    inputs[0] <- 100.
    let model = Model()
    Assert.Equal(2, (Step.toFunc step).Invoke(model.Root).Values.Length)

[<Fact>]
let ``Draws rebuild a curve for a prediction and an update`` () =
    let program =
        bayes {
            let! trend =
                approximateGaussianProcess "trend" [| 0.; 2.; 0. |] basis (Expr.Constant 1.5) (Expr.Constant 1.)
            let! _ = deterministic "values" trend.Values
            return ()
        }

    let draws = (build program).SamplePrior(40, 6UL)
    let predicted = draws.PredictCurve("trend", [| 0.; 2.; 0. |])
    let days = [| 0; 2; 0 |]
    let converted = draws.PredictCurve("trend", ReadOnlySpan days)
    let cancelable = draws.PredictCurve("trend", ReadOnlySpan days, TestContext.Current.CancellationToken)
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
        Assert.Equal<float>(expected, cancelable["trend"].Draws(i))
        Assert.Equal<float>(expected, updated["rebuilt"].Draws(i))

    Assert.Throws<ArgumentOutOfRangeException>(fun () -> draws.PredictCurve("trend", [| 5.1 |]) |> ignore) |> ignore

[<Fact>]
let ``A curve gives its straight line and its average`` () =
    let program =
        bayes {
            // The line passes through both values, and the repeat moves the average.
            let! trend =
                approximateGaussianProcess "trend" [| 0.; 2.; 0. |] basis (Expr.Constant 1.5) (Expr.Constant 1.)
            let struct (levelAtZero, slope) = trend.StraightLine()
            let struct (levelAtFour, _) = trend.StraightLine(at = 4.)
            let! _ = deterministic "values" trend.Values
            let! _ = deterministic "level at zero" levelAtZero
            let! _ = deterministic "level at four" levelAtFour
            let! _ = deterministic "slope" slope
            let! _ = deterministic "average" (trend.Average())
            return ()
        }

    let draw = (build program).SamplePrior(1, 6UL).GetDraw(0, 0)
    let first, second = draw["values", 0], draw["values", 1]
    Assert.Equal(first, draw["level at zero"], 1e-12)
    Assert.Equal((second - first) / 2., draw["slope"], 1e-12)
    Assert.Equal(2. * second - first, draw["level at four"], 1e-12)
    Assert.Equal((2. * first + second) / 3., draw["average"], 1e-12)
