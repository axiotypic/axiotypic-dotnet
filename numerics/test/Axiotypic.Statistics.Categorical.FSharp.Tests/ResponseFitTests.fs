// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.ResponseFitTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Axiotypic.Statistics.Regression
open Xunit

let private example counts =
    let classes = TableAxis.Create("choice", [| "yes"; "no"; "undecided" |])
    let design = DesignMatrixBuilder(1).Intercept().Build()
    CategoricalResponseSpec.Create(classes, Response.Multinomial(ReadOnlySpan [| counts |]), design)

let private near (expected: float) (actual: float) = Assert.Equal(expected, actual, 1e-9)

[<Fact>]
let ``class order and the risk set order need not agree`` () =
    let spec = example [| 2; 3; 5 |]
    let token = TestContext.Current.CancellationToken
    let nominal = MultinomialLogit.Fit(spec, referenceClass = 2, cancellationToken = token).GetFitOrThrow()
    let adjacent = AdjacentLogit.Fit(spec, token).GetFitOrThrow()
    let order = [| 2; 0; 1 |]
    let sequential = ContinuationRatio.Fit(spec, ReadOnlySpan order, token).GetFitOrThrow()
    let ordinal = CumulativeLogit.Fit(spec, OrdinalConstraints.Proportional, token).GetFitOrThrow()

    for p in
        [
            nominal.Predict(spec.Design)
            adjacent.Predict(spec.Design)
            sequential.Predict(spec.Design)
            ordinal.Predict(spec.Design)
        ] do
        Array.iter2 near [| 0.2; 0.3; 0.5 |] p

    let pooled = BinaryComparison.Pool(spec, ReadOnlySpan [| 0; 1 |], ReadOnlySpan [| 2 |], token).GetFitOrThrow()
    near 0.5 (pooled.FittedValues.ToArray()[0])
    near (log (2.0 / 3.0)) (AdjacentLogit.Contrast(nominal, spec.Design, 0).Values.ToArray()[0])
    Assert.Equal(3, OneVsRest.Fit(spec, token).Length)
    Assert.Equal(2, CumulativeLogit.Separate(spec, token).Length)

[<Fact>]
let ``allocation uses external priors and an absent class gives no fit`` () =
    let token = TestContext.Current.CancellationToken
    let spec = example [| 2; 3; 5 |]
    let fit = RetrospectiveLogit.Fit(spec, ReadOnlySpan [| 0.2; 0.3; 0.5 |], token).GetFitOrThrow()
    let p = fit.Allocate(spec.Design, ReadOnlySpan [| 1.0; 1.0; 1.0 |])
    Array.iter2 near [| 1.0 / 3.0; 1.0 / 3.0; 1.0 / 3.0 |] p
    near 0.0 (fit.PopulationIntercept(1))
    near 0.0 (fit.PopulationContrast(spec.Design, 1, 0).Values.ToArray()[0])

    match MultinomialLogit.Fit(example [| 2; 0; 5 |], cancellationToken = token).Value with
    | :? Separated -> ()
    | _ -> failwith "Expected a separation failure"
