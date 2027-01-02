// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ExpressionLookupTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

let private names = [| "A"; "A"; "B"; "B"; "C"; "C" |]
let private dose = [| 0.; 1.; 0.; 1.; 0.; 1. |]

let private clinics () = GroupIndex.Create(Series.Create(names, name = "clinic"), levels = [| "A"; "B"; "C" |])

[<Fact>]
let ``The short forms give the same density, gradient and draws as the explicit ones`` () =
    let clinic = clinics ()
    let improved = Response.Binomial([| 3; 6; 4; 9; 2; 5 |], 12)
    let model =
        bayes {
            let! a = parameterBy "a" clinic (Normal(0., 1.5))
            let! b = parameter "b" (Normal(0., 1.))
            do! observeSuccesses "improved" (Binomial(Functions.Logistic(a[clinic] + b * dose))) improved
            let! _ = deterministic "C less A" (a[2] - a[0])
            return ()
        }
        |> build

    // The same model with the methods that C# calls.
    let reference = Model()
    let a = reference.Parameter("a", Normal(0., 1.5), Dimension.ForGroups clinic)
    let b = reference.Parameter("b", Normal(0., 1.))
    let logOdds = Functions.ByRow(clinic, a) + b * Expr.Constant(ReadOnlySpan<float> dose)
    reference.Observe("improved", Binomial(Functions.Logistic logOdds), improved)
    let at (index: int) = Functions.Gather(a, ReadOnlySpan<int>([| index |]))
    reference.Deterministic("C less A", at 2 - at 0) |> ignore

    let position = [| 0.4; -0.2; -1.1; 0.7 |]
    Assert.Equal<float * float array>(evaluate reference position, evaluate model position)
    let options = NutsOptions(12UL, Chains = 2, Warmup = 100, Draws = 50)
    let rows (fit: Posterior) = [ for row in fit.Summary() -> struct (row.Name, row.Mean, row.Lower, row.Upper) ]
    let fit = model.Sample options
    let expected = reference.Sample options
    Assert.Equal<struct (string * float * float * float) list>(rows expected, rows fit)
    Assert.Equal<float>(expected["C less A"].Draws(), fit["C less A"].Draws())

[<Fact>]
let ``Lookups and arrays need no span or conversion`` () =
    let clinic = clinics ()
    let model = Model()
    let a = model.ParameterBy("a", Normal(0., 1.), clinic)
    let codes = [| 2; 0 |]
    model.Deterministic("bound", a[codes]) |> ignore
    model.Deterministic("literal", a[[| 2; 0 |]]) |> ignore
    model.Deterministic("sides", dose * a[1] - a[1] / [| 2. |]) |> ignore
    let draws = model.SamplePrior(10, 5UL)
    for name in [ "bound"; "literal" ] do
        Assert.Equal<float>(draws["a"].Draws 2, draws[name].Draws 0)
        Assert.Equal<float>(draws["a"].Draws 0, draws[name].Draws 1)
    for row in 0..5 do
        Assert.Equal<float>([| for x in draws["a"].Draws 1 -> dose[row] * x - x / 2. |], draws["sides"].Draws row)

    let block = GroupIndex.Create(Series.Create([| 1; 2; 3; 1; 2; 3 |], name = "block"), levels = [| 1; 2; 3 |])
    Assert.Throws<ArgumentException>("groups", fun () -> a[block] |> ignore) |> ignore
    Assert.Throws<ArgumentOutOfRangeException>("index", fun () -> a[3] |> ignore) |> ignore

[<Fact>]
let ``Arrays and lists of expressions have a sum`` () =
    let model = Model()
    let a = model.ParameterBy("a", Normal(0., 1.), clinics ())
    model.Deterministic("array", Array.sum [| a[0]; a[2] |]) |> ignore
    model.Deterministic("list", List.sum [ a[0]; a[2] ]) |> ignore
    model.Deterministic("sumBy", [| 0; 2 |] |> Array.sumBy (fun i -> a[i] * dose)) |> ignore
    model.Deterministic("empty", Array.sum Array.empty<Expr>) |> ignore
    let draws = model.SamplePrior(10, 5UL)
    let expected = Array.map2 (+) (draws["a"].Draws 0) (draws["a"].Draws 2)
    Assert.Equal<float>(expected, draws["array"].Draws())
    Assert.Equal<float>(expected, draws["list"].Draws())
    Assert.Equal<float>(expected, draws["sumBy"].Draws 1)
    Assert.All(draws["sumBy"].Draws 0, fun value -> Assert.Equal(0., value))
    Assert.All(draws["empty"].Draws(), fun value -> Assert.Equal(0., value))

[<Fact>]
let ``A method that takes an expression accepts a finite float`` () =
    let density (bounded: Expr -> Expr) =
        let model = Model()
        let x = model.Parameter("x", Normal(0., 1.))
        model.AddLogDensity(bounded x)
        evaluate model [| 0.3 |]

    // Written inside the call, each calculation would have to return an expression.
    let half = 0.5
    let lower, upper = half - 0.5, half + half
    let expected = density (fun x -> Functions.Clip(x, Expr.FromDouble 0., Expr.Constant 1.))
    Assert.Equal<float * float array>(expected, density (fun x -> Functions.Clip(x, 0., 1.)))
    Assert.Equal<float * float array>(expected, density (fun x -> Functions.Clip(x, lower, upper)))

    let x = Model().Parameter("x", Normal(0., 1.))
    for bad in [ nan; infinity; -infinity ] do
        let refuses name (call: unit -> Expr) =
            Assert.Throws<ArgumentOutOfRangeException>(name, (fun () -> call () |> ignore)) |> ignore
        refuses "value" (fun () -> Functions.Clip(x, 0., bad))
        refuses "value" (fun () -> Functions.Max(bad, x))
        refuses "value" (fun () -> Expr.FromDouble bad)
        refuses "right" (fun () -> x + bad)
        refuses "left" (fun () -> bad * x)
