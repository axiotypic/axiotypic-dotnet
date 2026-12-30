// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.MultinomialLogitTests

open System
open System.Threading
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Xunit

let private choice = TableAxis.Create("choice", [| "bus"; "car"; "walk" |])

let private fit (rows: int array array) options =
    let design = DesignMatrixBuilder(rows.Length).Intercept().Build()
    let spec = CategoricalResponseSpec.Create(choice, Response.Multinomial(ReadOnlySpan rows), design)
    MultinomialLogit.Fit(spec, options, CancellationToken.None)

[<Fact>]
let ``a constant gives the observed proportions and the log odds against the reference`` () =
    let coding = CodingOptions.Treatment.With(choice, Coding.Treatment "car")

    match fit [| [| 2; 3; 1 |]; [| 4; 1; 4 |] |] (CategoryFitOptions(Coding = coding)) with
    | :? CategoryResult.Regular as ok ->
        // The totals are 6, 4 and 5 of 15.
        Assert.Equal(6.0 / 15.0, ok.Fit.Probabilities[0], 1e-10)
        Assert.Equal(log (6.0 / 4.0), (ok.Fit.GetCoefficients "bus")[0], 1e-10)
        Assert.Equal(0.0, (ok.Fit.GetCoefficients "car")[0])
        Assert.Equal(log (5.0 / 4.0), (ok.Fit.GetCoefficients "walk")[0], 1e-10)
    | other -> failwith $"Expected a fit and found {other}"

[<Fact>]
let ``a class that no one chose is a failure with its position`` () =
    match fit [| [| 2; 3; 0 |]; [| 4; 1; 0 |] |] (CategoryFitOptions(Coding = CodingOptions.Sum)) with
    | :? CategoryResult.Failure as failure ->
        Assert.Equal(CategoryFitError.MissingClass, failure.Error)
        Assert.Equal(Nullable 2, failure.MissingClass)
    | other -> failwith $"Expected a failure and found {other}"
