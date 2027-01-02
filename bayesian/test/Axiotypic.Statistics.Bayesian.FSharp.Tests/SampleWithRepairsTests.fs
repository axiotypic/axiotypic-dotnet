// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.SampleWithRepairsTests

open Axiotypic.Statistics.Modeling
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

// The guide on convergence shows this model.
let private sites =
    let effects = [| 12.; 7.; -2.; 5.; 1.; 3.; 9.; 6. |]
    let errors = [| 9.; 7.; 10.; 8.; 6.; 8.; 7.; 11. |]
    bayes {
        let! mean = parameter "mean" (normal 0. 5.)
        let! spread = parameter "spread" (halfNormal 5.)
        let! site = parameterOn "site" (Dimension("site", 8)) (normal mean spread)
        do! observeValues "effect" (normal site (Expr.Constant errors)) effects
    }
    |> build

[<Fact>]
let ``A hierarchy in its slower form ends in a pass`` () =
    let repaired = sites.SampleWithRepairs(NutsOptions 1UL)
    repaired.ThrowIfFailed()
    Assert.False(repaired.Attempts[0].Passed)
    Assert.Equal(ParameterCoordinates.Standardized, repaired.Kept.Coordinates["site"])
    Assert.Equal<string list>([ "mean"; "spread"; "site" ], [ for variable in repaired.Fit.Variables -> variable.Name ])

[<Fact>]
let ``A policy limits the changes`` () =
    let policy = RepairPolicy(AllowCoordinates = false, MaxAttempts = 2, MaxRelativeWork = 4.)
    let repaired = sites.SampleWithRepairs(NutsOptions 1UL, policy)
    Assert.False repaired.Passed
    Assert.DoesNotContain(RepairChange.Coordinates, [ for attempt in repaired.Attempts -> attempt.Change ])
    Assert.Throws<SamplingCheckException>(fun () -> repaired.ThrowIfFailed()) |> ignore
