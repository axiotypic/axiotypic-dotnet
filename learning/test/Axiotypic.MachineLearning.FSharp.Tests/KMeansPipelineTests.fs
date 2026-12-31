// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.KMeansPipelineTests

open System
open System.IO
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Axiotypic.Numerics.Serialization
open Xunit

let private matrix columns (values: float array) =
    Tensor.Create(values, ReadOnlySpan [| nativeint (values.Length / columns); nativeint columns |])

/// The rows lie on the line through (0, 0) and (10, 10). Their mean is (5, 5).
let private line = matrix 2 [| 0.; 0.; 2.; 2.; 8.; 8.; 10.; 10. |]

let private fitLine () =
    ProjectionPipeline
        .Start(Transforms.PrincipalComponents(count = 1))
        .Then(Clusterers.KMeansFrom(matrix 1 [| -6.; 6. |]))
        .Fit
        line

/// Saves to memory and returns a stream at the start of the file.
let private saved (save: Stream -> unit) =
    let stream = new MemoryStream()
    save stream
    stream.Position <- 0L
    stream

[<Fact>]
let ``new rows get the cluster of the closest center after the projection`` () =
    // The functions pass on parameters without a type of their own, so each name must have a single overload.
    let start transform = ProjectionPipeline.Start transform
    let fit clusterer rows = (start (Transforms.PrincipalComponents 1)).Then(clusterer).Fit(rows)
    let fitted = fit (Clusterers.KMeansFrom(matrix 1 [| -6.; 6. |])) line
    let assign (pipeline: FittedKMeansPipeline) rows = pipeline.Assign rows

    // The mean has the component 0, which is equally far from both centers.
    Assert.Equal<int>([| 0; 0; 1 |], assign fitted (matrix 2 [| 4.; 4.; 5.; 5.; 6.; 6. |]))
    let centers = Array.zeroCreate<float> 2
    fitted.Model.Centers.FlattenTo(centers.AsSpan())
    Array.iter2
        (fun (expected: float) actual -> Assert.Equal(expected, actual, 1e-14))
        [| -(sqrt 32.); sqrt 32. |]
        centers
    Assert.Equal(2, fitted.FeatureCount)
    Assert.Equal(1, fitted.Components.ComponentCount)

[<Fact>]
let ``a loaded pipeline and loaded centers assign the same clusters`` () =
    // The last row is so far away that both squared distances round to the same number, so the lowest number wins.
    let queries = matrix 2 [| 4.; 4.; 5.; 5.; 6.; 6.; 1e100; 1e100 |]
    let fitted = fitLine ()
    use file = saved fitted.Save
    let loaded = FittedKMeansPipeline.Load file
    Assert.Equal(SavedTrainingData.None, loaded.TrainingData)
    Assert.Equal<int>([| 0; 0; 1; 0 |], loaded.Assign queries)
    Assert.Equal<int>(fitted.Assign queries, loaded.Assign queries)

    let model = Clusterers.KMeansFrom(matrix 2 [| 0.; 0.; 10.; 10. |]).Fit line
    use file = saved model.Save
    let loaded = KMeansModel.Load file
    Assert.Equal(SavedTrainingData.None, loaded.TrainingData)
    Assert.Equal<int>([| 0; 0; 1; 0 |], loaded.Assign queries)

    // Each kind of file has its own method.
    file.Position <- 0L
    let error = Assert.Throws<FormatException>(fun () -> FittedKMeansPipeline.Load file |> ignore)
    Assert.StartsWith("UnsupportedContent. ", error.Message, StringComparison.Ordinal)

[<Fact>]
let ``spans give the same clusters`` () =
    let plan = ProjectionPipeline.Start(Transforms.PrincipalComponents 1).Then(Clusterers.KMeans 2)
    let span = line.AsReadOnlyTensorSpan()
    let options = FitOptions(Seed = 42UL)
    let borrowed = plan.FitSpan(&span, options)
    let expected = plan.Fit(line, options).Assign line
    let assigned = Array.create 4 -1
    borrowed.AssignInto(&span, assigned.AsSpan())
    Assert.Equal<int>(expected, assigned)
    Assert.Equal(assigned[0], assigned[1])
    Assert.NotEqual(assigned[1], assigned[2])

[<Fact>]
let ``bad inputs and cancellation are reported`` () =
    let start = ProjectionPipeline.Start(Transforms.PrincipalComponents 1)

    Assert.Throws<ArgumentException>("clusterer", fun () -> start.Then(Clusterers.KMeansFrom line) |> ignore) |> ignore

    let fitted = fitLine ()

    Assert.Throws<ArgumentException>("features", fun () -> fitted.Assign(matrix 1 [| 1. |]) |> ignore) |> ignore

    let canceled = CancellationToken(canceled = true)

    Assert.Throws<OperationCanceledException>(fun () ->
        start.Then(Clusterers.KMeans 2).Fit(line, cancellationToken = canceled) |> ignore)
    |> ignore

    Assert.Throws<OperationCanceledException>(fun () -> fitted.Assign(line, canceled) |> ignore) |> ignore
