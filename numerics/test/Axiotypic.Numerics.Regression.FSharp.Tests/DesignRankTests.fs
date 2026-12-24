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
