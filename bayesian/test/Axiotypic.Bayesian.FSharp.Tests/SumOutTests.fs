// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.SumOutTests

open System
open System.Numerics.Tensors
open Xunit
open Axiotypic.Modeling
open Axiotypic.Bayesian

// The README has the same two models. The reference values of Axiotypic.Bayesian.Tests say where the counts come from.
// Every count is below 10, so each digit is one year.
let private accidents =
    "45410434063340263354531441553425223421322111130010110031032201110101000210001102"
    + "3311211112330001400010000010010"
    |> Seq.map (fun digit -> int digit - int '0')
    |> Seq.toArray

let private readings =
    [| 1.2; 1.9; 2.3; 2.1; 1.6; 2.8; 2.0; 1.4; 4.6; 5.2; 5.9; 4.9; 5.4; 3.5; 5.0; 4.3; 5.7; 5.1; 2.5; 4.8 |]

let private number = Expr.FromDouble

[<Fact>]
let ``a year of change matches the exact answer`` () =
    let model = Model()
    let logBefore = model.Parameter "logBefore"
    let logAfter = model.Parameter "logAfter"
    model.AddLogDensity(logBefore - Functions.Exp logBefore + logAfter - Functions.Exp logAfter)

    let counts = Expr.Constant(Array.map float accidents)
    let response = Response.Poisson(ReadOnlySpan<int> accidents)
    let logFactorials = Expr.Constant(Array.init accidents.Length response.LogFactorial)
    let logProbability logRate = counts * logRate - Functions.Exp logRate - logFactorials

    let years = accidents.Length
    let perYear applies terms =
        let table = Array2D.init years years (fun change year -> if applies change year then 1. else 0.)
        Functions.Dot(ReadOnlyTensorSpan<float> table, terms)
    let byYear =
        perYear (fun change year -> year < change) (logProbability logBefore)
        + perYear (fun change year -> year >= change) (logProbability logAfter)
        - number (log (float years))
    let total = Functions.LogSumExp byYear
    model.AddLogDensity total
    let names = Array.init years (fun i -> string (1851 + i))
    model.Deterministic("year", Functions.Exp(byYear - total), Dimension("year", names)) |> ignore

    let fit = model.Sample(NutsOptions(1851UL, Chains = 4, Warmup = 1000, Draws = 1000))
    let chances = fit["year"].Summaries() |> Seq.map _.Mean |> Seq.toArray
    Assert.Equal(1., Array.sum chances, 1e-12)
    let mean = chances |> Array.mapi (fun i p -> p * float (1851 + i)) |> Array.sum
    // The reference values give a mean of 1891.077 and a standard deviation of 2.446. The bound is a tenth of the latter.
    Assert.Equal(1891.077, mean, 0.245)
    Assert.Equal(1892, 1851 + Array.IndexOf(chances, Array.max chances))

[<Fact>]
let ``a mixture of ordered groups gives the chance of each group`` () =
    let model = Model()
    let share = model.Parameter("share", Beta(2., 2.))
    let low = model.Parameter("low", Normal(3., 3.))
    let gap = model.Parameter("gap", HalfNormal 3.)
    let sd = model.Parameter("sd", HalfNormal 1.)
    let first = Functions.Log share + Normal(low, sd).LogDensity readings
    let second = Functions.Log(number 1. - share) + Normal(low + gap, sd).LogDensity readings
    let either = Functions.LogAddExp(first, second)
    model.AddLogDensity(Functions.Sum either)
    model.Deterministic("fromFirst", Functions.Exp(first - either)) |> ignore

    let fit = model.Sample(NutsOptions(7UL, Chains = 4, Warmup = 1000, Draws = 1000))
    let chances = fit["fromFirst"]
    Assert.InRange(chances.Summary(0).Mean, 0.9, 1.)
    Assert.InRange(chances.Summary(10).Mean, 0., 0.1)

[<Fact>]
let ``log densities and log probabilities take arrays, spans and counts`` () =
    let normal = Normal(0., 1.)
    Assert.Equal(3, normal.LogDensity([| 1.; 2.; 3. |]).Length)
    Assert.Equal(3, normal.LogDensity(ReadOnlySpan [| 1; 2; 3 |]).Length)
    // One observed value for each of two scales.
    Assert.Equal(2, HalfNormal(Expr.Constant [| 1.; 2. |]).LogDensity([| 0.5 |]).Length)
    let counts = Response.Binomial(ReadOnlySpan<int> [| 1; 4 |], 5)
    Assert.Equal(2, BinomialLikelihood.FromLogit(number 0.3).LogProbability(counts).Length)
    Assert.Equal(2, BetaBinomial(number 1., number 2.).LogProbability(counts).Length)
