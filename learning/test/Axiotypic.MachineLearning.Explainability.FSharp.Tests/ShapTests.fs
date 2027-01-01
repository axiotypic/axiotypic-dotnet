// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Explainability.FSharp.Tests.ShapTests

open System
open System.Numerics.Tensors
open Axiotypic.Content
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Explainability
open Axiotypic.Numerics.RandomNumbers
open Xunit

[<Fact>]
let StandardizedRidgeHasTheSameContributionsAsInCSharp () =
    let reference = Tensor.Create([| 8.; 1.; 8.; 7.; 12.; 1.; 12.; 7. |], ReadOnlySpan [| 4n; 2n |])

    let rows = Tensor.Create([| 12.; 7. |], ReadOnlySpan [| 1n; 2n |])
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 1.))
    let model = plan.Fit(reference, [| 2.; 4.; 5.; 15. |])
    let result = Shap.Exact(model, reference, rows)
    let values = result.GetValues(0)
    Assert.Equal(6.5, result.BaseValue, 1e-12)
    Assert.Equal(2.8, values[0], 1e-12)
    Assert.Equal(2.4, values[1], 1e-12)
    Assert.Equal(11.7, result.Predictions[0], 1e-12)

[<Fact>]
let GroupedProbabilityUsesThePositiveLabel () =
    let reference = Tensor.Create([| 1.; 2.; 3.; 4.; 5.; 6. |], ReadOnlySpan [| 3n; 2n |])
    let rows = Tensor.Create([| 3.; 4. |], ReadOnlySpan [| 1n; 2n |])
    let model = Classifiers.PositiveShare(LabelRule(2., 7.)).Fit(reference, [| 7.; 2.; 7. |])

    let result = Shap.ExactBinary(model, reference, rows, ShapOutput.Probability, groups = [| [| 1; 0 |] |])

    Assert.Equal(2., result.PositiveLabel.Value)
    Assert.Equal(1. / 3., result.BaseValue, 1e-12)
    Assert.Equal(0., result.GetValues(0)[0])
    Assert.Equal<int>([| 1; 0 |], result.GetColumns(0).ToArray())

[<Fact>]
let LeastSquaresSplitsTheChangeFromFourToThirteen () =
    let training = Tensor.Create([| 0.; 0.; 0.; 2.; 2.; 0.; 2.; 2. |], ReadOnlySpan [| 4n; 2n |])
    let model = Regressors.OrdinaryLeastSquares().Fit(training, [| 5.; -1.; 9.; 3. |])
    let reference = Tensor.Create([| 0.; 0.; 2.; 2. |], ReadOnlySpan [| 2n; 2n |])
    let rows = Tensor.Create([| 4.; 0. |], ReadOnlySpan [| 1n; 2n |])
    let result = Shap.Linear(model, reference, rows)
    Assert.Equal(ShapMethod.Linear, result.Method)
    Assert.Equal(4., result.BaseValue, 1e-12)
    Assert.Equal(6., result.GetValues(0)[0], 1e-12)
    Assert.Equal(3., result.GetValues(0)[1], 1e-12)
    Assert.Equal(13., result.Predictions[0], 1e-12)

[<Fact>]
let LogisticSlopesExplainGroupedLogOdds () =
    let x = Tensor.Create([| 1.; 0.; 2.; 1.; 4.; 1.; 5.; 0. |], ReadOnlySpan [| 4n; 2n |])
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(1., LabelRule(2., 7.)))
    let model = plan.Fit(x, [| 2.; 7.; 7.; 7. |])
    let groups = [| [| 1; 0 |] |]
    let result = Shap.LinearBinary(model, x, x, ShapOutput.LogOdds, groups = groups)
    let exact = Shap.ExactBinary(model, x, x, ShapOutput.LogOdds, groups = groups)
    Assert.Equal(2., result.PositiveLabel.Value)
    Assert.Equal(ShapMethod.Linear, result.Method)

    for row in 0..3 do
        Assert.Equal(exact.GetValues(row)[0], result.GetValues(row)[0], 1e-12)

[<Fact>]
let PairedOrdersReportTheSeedAndSamplingError () =
    let x = Tensor.Create([| 1.; 0.; 2.; 1.; 4.; 1.; 5.; 0. |], ReadOnlySpan [| 4n; 2n |])
    let model = Regressors.Ridge(1.).Fit(x, [| 1.; 2.; 7.; 4. |])
    let exact = Shap.Exact(model, x, x)
    let result = Shap.Permutation(model, x, x, pairs = 3, seed = 42UL, maxDegreeOfParallelism = 2)
    Assert.Equal(ShapMethod.Permutation, result.Method)
    Assert.Equal(42UL, result.Seed.Value)
    Assert.Equal(3, result.PairCount)

    for row in 0..3 do
        for input in 0..1 do
            Assert.Equal(exact.GetValues(row)[input], result.GetValues(row)[input], 1e-12)
            Assert.Equal(0., result.GetStandardErrors(row)[input], 1e-12)

[<Fact>]
let OneReversePairExplainsGroupedProbabilitiesWithoutAnErrorEstimate () =
    let x = Tensor.Create([| 1.; 0.; 2.; 1.; 4.; 1.; 5.; 0. |], ReadOnlySpan [| 4n; 2n |])
    let model = Classifiers.Logistic(1., LabelRule(2., 7.)).Fit(x, [| 2.; 7.; 2.; 7. |])
    let groups = [| [| 1; 0 |] |]
    let result = Shap.PermutationBinary(model, x, x, ShapOutput.Probability, 1, 42UL, groups = groups)
    Assert.Equal(2., result.PositiveLabel.Value)
    Assert.True(result.GetStandardErrors(0).IsEmpty)
    Assert.Equal(result.Predictions[0] - result.BaseValue, result.GetValues(0)[0], 1e-12)

[<Fact>]
let ProgressCountsBatchesAndPairsAcrossQueries () =
    let x = Tensor.Create([| 1.; 0.; 2.; 1.; 4.; 1.; 5.; 0. |], ReadOnlySpan [| 4n; 2n |])
    let model = Classifiers.Logistic(1., LabelRule(2., 7.)).Fit(x, [| 2.; 7.; 2.; 7. |])
    let progress = ShapProgress()
    let limits = ShapLimits(MaxBatchRows = 3, Progress = progress)
    let token = TestContext.Current.CancellationToken
    Assert.False(progress.Read().TotalBatches.HasValue)

    let sampled =
        Shap.PermutationBinary(
            model,
            x,
            x,
            ShapOutput.Probability,
            pairs = 3,
            seed = 42UL,
            limits = limits,
            maxDegreeOfParallelism = 2,
            cancellationToken = token
        )

    let last = progress.Read()
    Assert.Equal(54L, last.TotalBatches.Value)
    Assert.Equal(sampled.BatchCount, last.CompletedBatches)
    Assert.Equal(12L, last.TotalPairs.Value)
    Assert.Equal(12L, last.CompletedPairs)

    let exact = ShapProgress()
    let exactLimits = ShapLimits(MaxBatchRows = 3, Progress = exact)
    Shap.ExactBinary(model, x, x, ShapOutput.LogOdds, limits = exactLimits, cancellationToken = token) |> ignore
    Assert.Equal(22L, exact.Read().CompletedBatches)
    Assert.Equal(0L, exact.Read().TotalPairs.Value)

    let linear = ShapProgress()
    let linearLimits = ShapLimits(MaxBatchRows = 3, Progress = linear)
    Shap.LinearBinary(model, x, x, ShapOutput.LogOdds, limits = linearLimits, cancellationToken = token) |> ignore
    Assert.Equal(4L, linear.Read().TotalBatches.Value)
    Assert.Equal(4L, linear.Read().CompletedBatches)

[<Fact>]
let ``the printed ranking keeps the largest input`` () =
    let x = Tensor.Create([| 0.; 0.; 0.; 1.; 1.; 0.; 1.; 1. |], ReadOnlySpan [| 4n; 2n |])
    let model = Regressors.OrdinaryLeastSquares().Fit(x, [| 0.; 8.; 2.; 10. |])
    let result = Shap.Linear(model, x, x)
    let options = ContentOptions(MaxRows = 1)
    let table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(options).Blocks))
    Assert.Equal("1", (table.Rows[0][0]).ToString())
    Assert.Equal("4", (table.Rows[0][1]).ToString())
    Assert.Contains("Linear", result.ToString(), StringComparison.Ordinal)
    Assert.Contains("1 row not shown", TextContentWriter.Render(result, options), StringComparison.Ordinal)

[<Fact>]
let LoopsOverPredictShuffleAColumnAndMoveAnInput () =
    // The examples in the package guide. GuideExampleTests.cs has the same numbers.
    let reference = Tensor.Create([| 8.; 1.; 8.; 7.; 12.; 1.; 12.; 7. |], ReadOnlySpan [| 4n; 2n |])
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 1.))
    let model = plan.Fit(reference, [| 2.; 4.; 5.; 15. |])
    let values = [| 8.; 3.; 9.; 6.; 10.; 2.; 11.; 7.; 12.; 4.; 9.; 1. |]
    let outcomes = [| 3.; 7.; 5.; 12.; 10.; 3. |]

    let error (data: double[]) =
        Metrics.RootMeanSquaredError(outcomes, model.Predict(Tensor.Create(data, ReadOnlySpan [| 6n; 2n |])))

    let rise column =
        let random = Philox 42UL

        List.average
            [
                for _ in 1..5 do
                    let order = [| 0..5 |]
                    random.Shuffle(order.AsSpan())
                    let mixed = Array.copy values
                    order |> Array.iteri (fun row source -> mixed[2 * row + column] <- values[2 * source + column])
                    error mixed - error values
            ]

    Assert.Equal(2.55, rise 0, 5e-3)
    Assert.Equal(1.85, rise 1, 5e-3)

    let predictAt value =
        model.Predict(Tensor.Create([| value; 1.; value; 7.; value; 1.; value; 7. |], ReadOnlySpan [| 4n; 2n |]))

    Assert.All(Array.zip (predictAt 8.) (predictAt 12.), (fun (low, high) -> Assert.Equal(5.6, high - low, 1e-12)))

[<Fact>]
let OppositeContributionsOfTwoHaveAMeanMagnitudeOfTwo () =
    let x = Tensor.Create([| 0.; 4. |], ReadOnlySpan [| 2n; 1n |])
    let model = Regressors.OrdinaryLeastSquares().Fit(x, [| 0.; 4. |])
    let result = Shap.Linear(model, x, x)
    Assert.Equal(-2., result.GetValues(0)[0], 1e-12)
    Assert.Equal(2., result.GetValues(1)[0], 1e-12)
    Assert.Equal(2., result.GetMeanAbsoluteContribution 0, 1e-12)
    let outside () = result.GetMeanAbsoluteContribution 1 |> ignore
    Assert.Throws<ArgumentOutOfRangeException>("input", outside) |> ignore
    Assert.Contains("on the Prediction scale for 2 query rows", result.ToString(), StringComparison.Ordinal)
