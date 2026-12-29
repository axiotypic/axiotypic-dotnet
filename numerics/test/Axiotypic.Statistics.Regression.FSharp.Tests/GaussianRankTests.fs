// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Reads the column that makes a Gaussian design rank deficient from F#. The C# tests check the rule in more detail.
module Axiotypic.Statistics.Regression.FSharp.Tests.GaussianRankTests

open System
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let ``a time in milliseconds and in seconds is refused and the later column is named`` () =
    let milliseconds = [| for i in 0..19 -> 1_766_000_000_000.0 + 7_919.0 * float (i * i) |]
    let response = [| for i in 0..19 -> float (i % 3) |]

    let fit names columns =
        let builder = DesignMatrixBuilder().Intercept()

        for name, values: float array in List.zip names columns do
            builder.Continuous(name, ReadOnlySpan values) |> ignore

        RegressionSpec(builder.Build(), Response.Gaussian(ReadOnlySpan response), Link.Identity)
        |> GeneralizedLinearModel.FitGaussian

    let result = fit [ "ms"; "s" ] [ milliseconds; milliseconds |> Array.map (fun value -> value / 1000.0) ]

    match result.Value with
    | :? RankDeficient as refused ->
        match refused.AliasedColumn with
        | null -> failwith "No column was named."
        | column -> Assert.Equal("s", column.DisplayName)
    | other -> failwith $"Unexpected result: {other}"

    let error = Assert.Throws<InvalidOperationException>(fun () -> result.GetFitOrThrow() |> ignore)
    Assert.Contains("the column 's' is", error.Message, StringComparison.Ordinal)
    Assert.Contains("the column 's' is", string result, StringComparison.Ordinal)
    Assert.Equal(TextContentWriter.Render result, string result)
    let success = fit [ "ms" ] [ milliseconds ]
    Assert.Equal(2, success.GetFitOrThrow().Rank)
    Assert.Equal(string (success.GetFitOrThrow()), string success)
