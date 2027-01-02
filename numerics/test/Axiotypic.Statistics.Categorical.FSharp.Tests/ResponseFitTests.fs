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
let ``log odds with a continuous predictor match the observed odds and a missing cell gives no fit`` () =
    let token = TestContext.Current.CancellationToken
    let classes = TableAxis.Create("choice", [| "yes"; "no"; "undecided" |])
    let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 0.0; 1.0 |]).Build()

    let fit (first: int array) =
        let counts = Response.Multinomial(ReadOnlySpan [| first; [| 5; 4; 6 |] |])
        let spec = CategoricalResponseSpec.Create(classes, counts, design)
        MultinomialLogit.Fit(spec, referenceClass = 2, cancellationToken = token)

    // Two profiles and two coefficients per class reproduce the observed proportions.
    let odds = (fit [| 2; 3; 5 |]).GetFitOrThrow().LogOdds(design, 0, 1)
    let covariance i j = odds.Covariance[ReadOnlySpan [| nativeint i; nativeint j |]]
    Array.iter2 near [| log (2.0 / 3.0); log (5.0 / 4.0) |] (odds.Values.ToArray())
    near (1.0 / 2.0 + 1.0 / 3.0) (covariance 0 0)
    near 0.0 (covariance 0 1)
    near (1.0 / 5.0 + 1.0 / 4.0) (covariance 1 1)

    match (fit [| 2; 0; 5 |]).Value with
    | :? Separated
    | :? NotConverged -> ()
    | other -> failwith $"Expected no fit but found {other}"

[<Fact>]
let ``a positive ordinal slope favors higher classes and an absent class stops every joint model`` () =
    let token = TestContext.Current.CancellationToken
    let classes = TableAxis.Create("answer", [| "low"; "middle"; "high" |])
    let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 0.0; 1.0 |]).Build()

    let spec first second =
        CategoricalResponseSpec.Create(classes, Response.Multinomial(ReadOnlySpan [| first; second |]), design)

    // The odds of an answer at or below each cut are 1 and 2 at x = 0. They halve at x = 1.
    let rising = spec [| 3; 1; 2 |] [| 2; 1; 3 |]
    let fit = CumulativeLogit.Fit(rising, cancellationToken = token).GetFitOrThrow()
    Array.iter2 near [| 0.0; log 2.0; log 2.0 |] (fit.Coefficients.ToArray())

    let absent = spec [| 3; 0; 2 |] [| 2; 0; 3 |]

    let failures: (obj | null) array =
        [|
            CumulativeLogit.Fit(absent, cancellationToken = token).Value
            AdjacentLogit.Fit(absent, token).Value
            ContinuationRatio.Fit(absent, ReadOnlySpan [| 0; 1; 2 |], token).Value
            RetrospectiveLogit.Fit(absent, cancellationToken = token).Value
        |]

    for failure in failures do
        Assert.IsType<Separated>(failure) |> ignore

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

[<Fact>]
let ``C30 paired wins give the same odds in the table and the binary model`` () =
    let token = TestContext.Current.CancellationToken
    let items = TableAxis.Create("winner", [| "A"; "B"; "C" |])
    let pairs = [| PairedComparison(2, 0, 4, 1); PairedComparison(1, 2, 2, 4); PairedComparison(0, 1, 1, 2) |]
    let fit = PairedComparison.BradleyTerry(items, ReadOnlySpan pairs, Coding.Sum(), token).GetFitOrThrow()
    near (-log 2.0) fit.Coefficients[0]
    near 0.0 fit.Coefficients[1]
    near 0.8 fit.FittedValues[0]
    let spec = SplitCategories.PairWinner(items, ReadOnlySpan pairs)

    match LogLinear.Fit(spec, LogLinearOptions(), token) with
    | :? TableFitResult.Regular as result ->
        near fit.LogLikelihood result.Fit.LogLikelihood
        near 0.8 (result.Fit.ConditionalProbabilities(items, "C")[0])
    | _ -> failwith "Expected a regular fit"

    let unbeaten = [| PairedComparison(0, 1, 1, 0); PairedComparison(1, 2, 1, 1) |]

    match PairedComparison.BradleyTerry(items, ReadOnlySpan unbeaten, cancellationToken = token).Value with
    | :? Separated as failure -> Assert.Equal(0, failure.Iterations)
    | _ -> failwith "Expected separation before fitting"
