// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Calls the report on aliased designs from F#. The C# tests check its results in more detail.
module Axiotypic.Statistics.Regression.FSharp.Tests.EstimableFitTests

open System
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let ``a group difference has an estimate and a single coefficient is refused`` () =
    let design =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous("A", ReadOnlySpan [| 1.0; 1.0; 0.0; 0.0; 0.0 |])
            .Continuous("B", ReadOnlySpan [| 0.0; 0.0; 1.0; 1.0; 1.0 |])
            .Build()

    let spec = RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 1.0; 3.0; 4.0; 6.0; 8.0 |]), Link.Identity)
    let fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow()
    let aliased = [ for column in fit.DesignRank.AliasedColumns -> column.DisplayName ]
    Assert.Equal<string list>([ "B" ], aliased)

    // The group means are 2 and 6. The residual sum of squares is 10 on 3 degrees of freedom.
    let difference = Contrast.Linear(design.Schema, ReadOnlySpan [| 0.0; -1.0; 1.0 |], "B - A")
    let test = fit.Estimate(difference)[0]
    Assert.True(fit.DesignRank.IsEstimable difference)
    Assert.Equal(4.0, test.Estimate, 1e-12)
    Assert.Equal(sqrt (10.0 / 3.0 * (1.0 / 2.0 + 1.0 / 3.0)), test.StandardError, 1e-12)

    let single = Contrast.ForColumn design.Schema.Columns[1]
    Assert.False(fit.DesignRank.IsEstimable single)
    let error = Assert.Throws<ArgumentException>(fun () -> fit.Estimate single |> ignore)
    Assert.Contains("'A' is not estimable", error.Message, StringComparison.Ordinal)
    Assert.Equal(2, DesignRank.Find(design, tolerance = 1e-12).Rank)

[<Fact>]
let ``a fit and its result print what is estimable`` () =
    let design =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous("A", ReadOnlySpan [| 1.0; 1.0; 1.0; 0.0; 0.0; 0.0 |])
            .Continuous("B", ReadOnlySpan [| 0.0; 0.0; 0.0; 1.0; 1.0; 1.0 |])
            .Continuous("age", ReadOnlySpan [| 30.0; 40.0; 50.0; 35.0; 45.0; 60.0 |])
            .Build()

    let response = Response.Gaussian(ReadOnlySpan [| 12.0; 23.0; 36.0; 20.0; 30.0; 49.0 |])
    let result = GeneralizedLinearModel.FitEstimable(RegressionSpec(design, response, Link.Identity))
    let fit = result.GetFitOrThrow()
    Assert.StartsWith("The design has 4 columns and rank 3.\n", string fit)
    Assert.Equal(string fit, $"%O{result}")
    Assert.Matches(@"(?m)^A +not estimable *$", string fit)
    Assert.Matches(@"(?m)^age +[\d.]+ +[\d.]+ ", string fit)
    Assert.Equal(MarkdownContentWriter.Render fit, MarkdownContentWriter.Render result)
    Assert.Equal(TextContentWriter.Render(fit.ToContent ContentOptions.Default), string fit)

[<Fact>]
let ``a recorded fit prints its result`` () =
    let design = DesignMatrixBuilder().Intercept().Continuous("age", ReadOnlySpan [| 1.0; 2.0; 3.0; 4.0 |]).Build()

    let fit (counts: int array) =
        let spec = RegressionSpec(design, Response.Binomial(ReadOnlySpan counts, 5), Link.Logit)
        GeneralizedLinearModel.FitBinomial(spec, CountFitOptions())

    let run = fit [| 1; 3; 2; 4 |]
    Assert.Equal(run.GetFitOrThrow() |> string, string run)
    Assert.Equal(HtmlContentWriter.Render run.Result, HtmlContentWriter.Render run)
    let separated = fit [| 0; 0; 5; 5 |]
    Assert.StartsWith("Warning: The model was not fitted.", $"%O{separated}")
    Assert.Equal(string separated.Result, string separated)
