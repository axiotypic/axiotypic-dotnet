// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ParameterCoordinatesTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

[<Fact>]
let ``Each function gives the model of the core in both forms`` () =
    let groups = GroupIndex.Create(Series.Create([| "B"; "A"; "B" |], name = "group"), levels = [| "A"; "B" |])
    let sites = Dimension("site", 3)
    let program coordinates =
        bayes {
            let! spread = parameter "spread" (halfNormal 1.)
            let! single = parameterWith "single" (normal 1. spread) coordinates
            let! site = parameterOnWith "site" sites (studentT 4. single spread) coordinates
            let! group = scope "study" (parameterByWith "group" groups (normal 0. spread) coordinates)
            do! observeValues "y" (normal (site + byRow groups group) 0.5) [| 2.1; 3.4; 2.9 |]
        }
        |> build
    let reference coordinates =
        let model = Model()
        let spread = model.Parameter("spread", HalfNormal 1.)
        let single = model.Parameter("single", Normal(1., spread), null, coordinates)
        let site = model.Parameter("site", StudentT(4., single, spread), sites, coordinates)
        let group = model.ParameterBy("study.group", Normal(0., spread), groups, coordinates)
        let mean = site + group[groups]
        model.Observe("y", Normal(mean, 0.5), [| 2.1; 3.4; 2.9 |])
        model
    let position = [| log 0.8; 0.6; -1.1; 0.3; 1.7; 0.2; -0.9 |]
    for coordinates, suffix in [ ParameterCoordinates.Values, ""; ParameterCoordinates.Standardized, ".z" ] do
        let model = program coordinates
        Assert.Equal<float * float array>(evaluate (reference coordinates) position, evaluate model position)
        Assert.Equal<string list>(
            [ "spread"; "single" + suffix; "site" + suffix; "study.group" + suffix ],
            [ for parameter in model.Compile().Parameters -> parameter.Name ]
        )

// Both forms have the same posterior, so the difference between two means is only Monte Carlo error.
[<Fact>]
let ``Both forms give the same estimates`` () =
    let sites = Dimension("site", [| "north"; "south"; "east"; "west"; "center" |])
    let fit coordinates seed =
        let model =
            bayes {
                let! mean = parameter "mean" (normal 0. 5.)
                let! level = parameterOnWith "level" sites (normal mean 2.) coordinates
                do! observeValues "reading" (normal level 2.) [| 2.1; -0.4; 1.7; 3.2; 0.9 |]
            }
            |> build
        let fit = model.Sample(NutsOptions(seed))
        Assert.True(fit.CheckSampling().Passed)
        fit
    let values = fit ParameterCoordinates.Values 1UL
    let standardized = fit ParameterCoordinates.Standardized 2UL
    for element in 0 .. sites.Length - 1 do
        let left = values["level"].Summary element
        let right = standardized["level"].Summary element
        let error = sqrt (left.MonteCarloStandardError ** 2. + right.MonteCarloStandardError ** 2.)
        Assert.InRange(left.Mean - right.Mean, -5. * error, 5. * error)

[<Fact>]
let ``Coefficients have the model of the core in both forms`` () =
    let x = [| -1.; 0.; 2. |]
    let design = DesignMatrixBuilder().Intercept().Continuous<float>("x", x).Build()
    let spec = RegressionSpec(design, Response.Gaussian([| 0.1; 0.9; 3.2 |]), Link.Identity)
    let scales (spread: Expr) = Functions.Concat(Expr.Constant 5., spread)
    let program coordinates =
        bayes {
            let! spread = parameter "spread" (halfNormal 1.)
            let! beta = coefficientsWith "beta" design.Schema (normal 0. (scales spread)) coordinates
            do! observeGaussian "y" spec beta (Expr.FromDouble 1.)
        }
        |> build
    let reference coordinates =
        let model = Model()
        let spread = model.Parameter("spread", HalfNormal 1.)
        let beta = model.Coefficients("beta", design.Schema, Normal(0., scales spread), coordinates)
        model.Observe("y", spec, beta, Expr.FromDouble 1.)
        model
    let position = [| log 0.8; 0.6; -1.1 |]
    for coordinates, sampled in [ ParameterCoordinates.Values, "beta"; ParameterCoordinates.Standardized, "beta.z" ] do
        let model = program coordinates
        Assert.Equal<float * float array>(evaluate (reference coordinates) position, evaluate model position)
        Assert.Equal<string list>(
            [ "spread"; sampled ],
            [ for parameter in model.Compile().Parameters -> parameter.Name ]
        )
        let prior = model.SamplePrior(5, 1UL)
        Assert.Same(design.Schema, prior["beta"].Schema)

[<Fact>]
let ``A prior without a standardized form is refused`` () =
    let program =
        bayes {
            let! _ = parameterWith "rate" (halfNormal 1.) ParameterCoordinates.Standardized
            return ()
        }
    let error = Assert.Throws<ArgumentException>(fun () -> build program |> ignore)
    Assert.Contains("Use Normal or StudentT", error.Message)
