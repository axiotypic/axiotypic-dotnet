// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.Regression.FSharp.Tests.DesignRankTests

open System
open Axiotypic.Modeling
open Axiotypic.Numerics.Regression
open Xunit

[<Fact>]
let ``The example in the README names the column to remove`` () =
    let milliseconds = [| 1766534400250.0; 1766534407125.0; 1766534415500.0; 1766534431875.0 |]
    let seconds = milliseconds |> Array.map (fun time -> time / 1000.0)

    let design =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous("milliseconds", ReadOnlySpan milliseconds)
            .Continuous("seconds", ReadOnlySpan seconds)
            .Build()

    let result = DesignRank.Create design
    Assert.Equal(2, result.Rank)
    Assert.Equal("seconds", (Assert.Single result.AliasedColumns).DisplayName)
    Assert.Equal(DesignRank.DefaultTolerance, result.Tolerance)
    Assert.Equal(1e-10, DesignRank.Create(design, tolerance = 1e-10).Tolerance)

[<Fact>]
let ``The example in the README tells a difference from a single coefficient`` () =
    let design =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous("a", ReadOnlySpan [| 1.0; 1.0; 0.0; 0.0 |])
            .Continuous("b", ReadOnlySpan [| 0.0; 0.0; 1.0; 1.0 |])
            .Build()

    let result = DesignRank.Create design
    let single = Contrast.ForColumn design.Schema.Columns[1]
    let difference = Contrast.Linear(design.Schema, ReadOnlySpan [| 0.0; 1.0; -1.0 |], "a minus b")
    Assert.Equal<bool>([| false; true |], result.AreEstimable(Contrast.Stack(single, difference)))

[<Fact>]
let ``The example in the README estimates a difference and refuses a single coefficient`` () =
    let groups =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous("a", ReadOnlySpan [| 1.0; 1.0; 0.0; 0.0 |])
            .Continuous("b", ReadOnlySpan [| 0.0; 0.0; 1.0; 1.0 |])
            .Build()

    let single = Contrast.ForColumn groups.Schema.Columns[1]
    let difference = Contrast.Linear(groups.Schema, ReadOnlySpan [| 0.0; 1.0; -1.0 |], "a minus b")
    let measured = RegressionSpec(groups, Response.Gaussian(ReadOnlySpan [| 3.0; 5.0; 8.0; 10.0 |]), Link.Identity)
    let groupFit = GeneralizedLinearModel.FitEstimable(measured).GetFitOrThrow()

    // The means are 4 and 9, and the residual variance is 4 / 2. Each mean has two rows.
    let change = groupFit.Estimate(difference)[0]
    Assert.Equal(-5.0, change.Estimate, 1e-12)
    Assert.Equal(sqrt 2.0, change.StandardError, 1e-12)
    Assert.Equal(25.0 / 2.0, groupFit.WaldTest(difference.EqualTo()).Statistic, 1e-11)
    Assert.Equal("b", (Assert.Single groupFit.DesignRank.AliasedColumns).DisplayName)

    let error = Assert.Throws<ArgumentException>(fun () -> groupFit.Estimate single |> ignore)
    Assert.Contains("'a'", error.Message)
