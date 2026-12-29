// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.HunterTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing
open Xunit

// One row per hunter in C45-synthetic.
let private build centered =
    let blocks a b c = Array.concat [ Array.create 12 a; Array.create 14 b; Array.create 12 c ]
    let ages = blocks 30. 40. 50.
    let trips = blocks 20. 33. 50.
    let counts =
        Array.concat
            [
                [| 0; 1; 1; 2; 2; 3; 3; 3; 4; 5; 7; 10 |]
                [| 2; 3; 4; 5; 6; 7; 7; 8; 9; 10; 12; 14; 16; 21 |]
                [| 1; 2; 3; 4; 5; 5; 6; 7; 8; 10; 13; 18 |]
            ]
    let model = Model()
    let years = Expr.Constant(ReadOnlySpan<float> ages) - Array.average ages
    let coefficientSd = sqrt 1000.
    let prior = Normal(0., coefficientSd)
    let intercept = model.Parameter("intercept", prior)
    let slope = model.Parameter("slope", prior)
    let quadratic = model.Parameter("quadratic", prior)
    let eta = intercept + slope * years + quadratic * years * years
    let precision = model.Parameter("precision", Gamma(0.001, 0.001))
    let sd = model.Deterministic("sd", 1. / Functions.Sqrt precision)
    let hunters = Dimension("hunter", ages.Length)
    let effect =
        if centered then
            model.Parameter("effect", Normal(0., sd), hunters)
        else
            let z = model.Parameter("z", Normal(0., 1.), hunters)
            model.Deterministic("effect", sd * z)
    let logCount = Expr.Constant(Offset.LogExposure(trips).Values) + eta + effect
    model.Observe("counts", Poisson(Functions.Exp logCount), Response.Poisson(counts))

    let fresh = model.Parameter("fresh", Normal(0., 1.))
    let knownCount = 10. * Functions.Exp(eta[0] + effect[0])
    let newCount = 10. * Functions.Exp(eta[0] + sd * fresh)
    model.Deterministic("marginalRate", Functions.Exp(eta[0] + sd * sd / 2.)) |> ignore
    model.Outcome("known", Poisson knownCount, 1)
    model.Outcome("new", Poisson newCount, 1)
    model

[<Theory>]
[<InlineData(true, -152.20529834237067)>]
[<InlineData(false, -178.5448912036486)>]
let ``C45 the same joint density gives rates for a known and a new hunter`` (centered: bool, expected: float) =
    let model = build centered
    let point = Array.zeroCreate<float>(model.Compile().CoordinateCount)
    point[0] <- -1.5
    point[1] <- 0.02
    point[2] <- -0.006
    point[3] <- log 4.
    point[4] <- if centered then -0.25 else -0.5
    let density, _ = evaluate model point
    Assert.Equal(expected, density, 1e-10)

    // Only check identities at joint draws here. The C# test runs the long chains.
    let options = NutsOptions(4504UL, Chains = 1, Warmup = 50, Draws = 20)
    let fit = model.Sample(options, [| point |])
    let means = model.PredictExpectedResponse fit
    let known = means["known"].Draws()
    let fresh = means["new"].Draws()
    let observed = means["counts"].Draws 0
    for i in 0 .. fit.Draws - 1 do
        let p = fit.GetDraw(0, i)
        let eta = p["intercept"] - 10. * p["slope"] + 100. * p["quadratic"]
        let sd = 1. / sqrt p["precision"]
        Assert.Equal(observed[i] / 2., known[i], 1e-10)
        Assert.Equal(10. * exp (eta + sd * p["fresh"]), fresh[i], 1e-10)
        Assert.Equal(exp (eta + 0.5 / p["precision"]), p["marginalRate"], 1e-10)
