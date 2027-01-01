// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Checks the F# examples of the package guides on choosing columns and on many locations. The two files called
/// GuideExampleTests.cs have the same examples in C#.
module Axiotypic.MachineLearning.FSharp.Tests.GuideExampleTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses
open Xunit

let private select (features: inref<ReadOnlyTensorSpan<float>>, columns: int[]) =
    let rows, width = int features.Lengths[0], int features.Lengths[1]
    let cells = Array.zeroCreate (rows * width)
    features.FlattenTo(Span cells)
    let values =
        [|
            for row in 0 .. rows - 1 do
                for column in columns -> cells[row * width + column]
        |]
    Tensor.Create(values, ReadOnlySpan [| nativeint rows; nativeint columns.Length |])

type ChosenColumns(featureCount: int, kept: int[], model: IBinaryClassificationModel, rule: LabelRule) =
    inherit BinaryClassificationModel(featureCount, rule)
    member _.Kept = kept

    override _.PredictLogOddsCore(features: inref<ReadOnlyTensorSpan<float>>, destination: Span<float>) =
        // With no column left, the model ignores the features.
        if kept.Length = 0 then
            model.PredictLogOddsInto(&features, destination)
        else
            let chosen = select(&features, kept).AsReadOnlyTensorSpan()
            model.PredictLogOddsInto(&chosen, destination)

type ChooseThenFit(choosePenalty: float, fitPenalty: float) =
    inherit BinaryClassifier<ChosenColumns>()

    override this.FitCore
        (
            features: inref<ReadOnlyTensorSpan<float>>,
            targets: ReadOnlySpan<float>,
            options: FitOptions,
            token: CancellationToken
        ) =
        // The targets are 1 and 0 here, so the lasso can fit them as numbers.
        let slopes = Regressors.Lasso(choosePenalty).FitSpan(&features, targets, options, token).Slopes.ToArray()
        let kept =
            [|
                for column in 0 .. slopes.Length - 1 do
                    if slopes[column] <> 0. then column
            |]

        let model: IBinaryClassificationModel =
            if kept.Length = 0 then
                Classifiers.PositiveShare().FitSpan(&features, targets, options, token)
            else
                let chosen = select(&features, kept).AsReadOnlyTensorSpan()
                Classifiers.Logistic(fitPenalty).FitSpan(&chosen, targets, options, token)

        ChosenColumns(slopes.Length, kept, model, this.LabelRule)

let private matrix columns (values: float[]) =
    Tensor.Create(values, ReadOnlySpan [| nativeint (values.Length / columns); nativeint columns |])

[<Fact>]
let ``a classifier fits only the columns that the lasso chose`` () =
    // Hours of practice, hours of sleep and height in centimeters.
    let students =
        matrix
            3
            [|
                1.
                7.
                171.
                2.
                8.
                160.
                3.
                6.
                182.
                4.
                9.
                168.
                5.
                7.
                175.
                6.
                6.
                163.
                7.
                8.
                170.
                8.
                7.
                181.
                9.
                9.
                165.
                10.
                8.
                174.
            |]
    let passed = [| 0.; 0.; 0.; 0.; 1.; 0.; 1.; 1.; 1.; 1. |]

    let plan = Pipeline.Start(Transforms.Standardize()).Then(ChooseThenFit(choosePenalty = 2., fitPenalty = 1.))
    let fitted = plan.Fit(students, passed)
    let chances = fitted.PredictProbabilities(matrix 3 [| 3.; 8.; 170.; 8.; 6.; 165. |])
    Assert.Equal(0, Assert.Single fitted.Model.Kept)
    Assert.Equal(0.240, chances[0], 5e-4)
    Assert.Equal(0.760, chances[1], 5e-4)

    let none = Pipeline.Start(Transforms.Standardize()).Then(ChooseThenFit(100., 1.)).Fit(students, passed)
    Assert.Empty none.Model.Kept
    Assert.Equal(0.5, none.PredictProbabilities(students)[0])

[<Fact>]
let ``a model for each group of locations predicts the heights`` () =
    // The height in meters at 900 places, 1 km apart.
    let places =
        [|
            for east in 0. .. 29. do
                for north in 0. .. 29. -> [| east; north |]
        |]
    let height (place: float[]) = 50. + 20. * sin (place[0] / 4.) + 10. * cos (place[1] / 3.)
    let heights = Array.map height places
    let mean = Array.average heights

    let groups = Clusterers.KMeans(clusters = 6).Fit(matrix 2 (Array.concat places), FitOptions(Seed = 1UL))
    let kernel = Kernels.SquaredExponential(variance = 200., lengthScale = 5.)
    let plan = GaussianProcessRegressors.Exact(kernel, noiseVariance = 0.01)

    let numbers = groups.Assign(matrix 2 (Array.concat places))
    let models =
        [|
            for group in 0..5 do
                let rows =
                    [|
                        for row in 0 .. places.Length - 1 do
                            if numbers[row] = group then row
                    |]
                let features = rows |> Array.collect (fun row -> places[row]) |> matrix 2
                plan.Fit(features, rows |> Array.map (fun row -> heights[row] - mean))
        |]

    let predict place =
        let query = matrix 2 place
        mean + models[groups.Assign(query)[0]].Predict(query)[0]

    Assert.Equal(53.7, predict [| 2.5; 7.5 |], 0.05)
    Assert.Equal(41.6, predict [| 20.5; 18.5 |], 0.05)
