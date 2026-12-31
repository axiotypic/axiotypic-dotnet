// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.KMeansTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Xunit

let private matrix columns (values: 'T array) =
    Tensor.Create(values, ReadOnlySpan [| nativeint (values.Length / columns); nativeint columns |])

let private centers (model: KMeansModel) =
    let values = Array.zeroCreate<float>(model.ClusterCount * model.FeatureCount)
    model.Centers.FlattenTo(values.AsSpan())
    values

let private rows = matrix 1 [| 0.; 2.; 8.; 10. |]

[<Fact>]
let SuppliedCentersMoveToTheMeansOfTheirRows () =
    // The functions pass on parameters without a type of their own, so each name must have a single overload.
    let fit first rows = Clusterers.KMeansFrom(first).Fit(rows)
    let assign (model: KMeansModel) rows = model.Assign rows
    let model = fit (matrix 1 [| 0.; 10. |]) rows
    Assert.Equal<float>([| 1.; 9. |], centers model)
    Assert.Equal(4., model.SumOfSquaredDistances)
    Assert.Equal<int>([| 0; 0; 1 |], assign model (matrix 1 [| 4.; 5.; 6. |]))
    Assert.Equal<float>([| 1.; 9. |], centers model)

[<Fact>]
let ASeedFindsTheSameClustersWithAnyNumberOfWorkers () =
    let plan = Clusterers.KMeans(clusters = 2, starts = 5, tolerance = 0., maxIterations = 20)
    let serial = plan.Fit(rows, FitOptions(Seed = 42UL))
    let shared = plan.Fit(rows, FitOptions(Seed = 42UL, MaxDegreeOfParallelism = 8))
    Assert.Equal<float>([| 1.; 9. |], Array.sort (centers serial))
    Assert.Equal<float>(centers serial, centers shared)

    // The first and last rows share a cluster, whichever number it has.
    let assigned = serial.Assign(matrix 1 [| 3.; 7.; -5. |])
    Assert.Equal(assigned[0], assigned[2])
    Assert.NotEqual(assigned[0], assigned[1])

[<Fact>]
let SpansAndOtherNumberTypesGiveTheSameModel () =
    let plan = Clusterers.KMeansFrom(matrix 1 [| 0.; 10. |])
    let span = rows.AsReadOnlyTensorSpan()
    let borrowed = plan.FitSpan(&span)
    let whole = plan.FitNumeric(matrix 1 [| 0; 2; 8; 10 |])
    Assert.Equal<float>([| 1.; 9. |], centers borrowed)
    Assert.Equal<float>([| 1.; 9. |], centers whole)

    let assigned = Array.create 4 -1
    borrowed.AssignInto(&span, assigned.AsSpan())
    Assert.Equal<int>([| 0; 0; 1; 1 |], assigned)
    Assert.Equal<int>([| 0; 1 |], borrowed.AssignNumeric(matrix 1 [| 4.f; 6.f |]))

[<Fact>]
let BadInputsAndCancellationAreReported () =
    Assert.Throws<ArgumentOutOfRangeException>("clusters", fun () -> Clusterers.KMeans 0 |> ignore) |> ignore

    Assert.Throws<ArgumentException>("features", fun () -> Clusterers.KMeans(5).Fit rows |> ignore) |> ignore

    use source = new CancellationTokenSource()
    source.Cancel()

    let error =
        Assert.Throws<OperationCanceledException>(fun () ->
            Clusterers.KMeans(2).Fit(rows, cancellationToken = source.Token) |> ignore)

    Assert.Equal(source.Token, error.CancellationToken)
