// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Onnx.FSharp.Tests.OnnxExporterTests

open System
open System.IO
open System.Numerics.Tensors
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Onnx
open Xunit

let private matrix (values: double[]) =
    Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint (values.Length / 2); 2n |]))

let private days = matrix [| 0.; 10.; 0.; 14.; 2.; 10.; 2.; 14. |]
let private rentals = [| 4.; 8.; 12.; 16. |]

/// Saves a pipeline and loads it again without naming the type of its model.
let private reload (save: Stream -> unit) =
    use file = new MemoryStream()
    save file
    file.Position <- 0L
    Pipeline.Load<IRegressionModel>(file)

// The C# tests run the graphs in ONNX Runtime. These tests check that F# finds each overload without an annotation.
[<Fact>]
let ``A typed fit and an interface-typed loaded model give the same graph`` () =
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 4.))

    let fitted = plan.Fit(days, rentals)
    let loaded = reload (fun file -> fitted.Save file)
    let wide = OnnxExporter.Export(fitted)
    let narrow = OnnxExporter.Export(fitted, OnnxPrecision.Single)
    Assert.NotEqual<byte[]>(wide, narrow)
    Assert.Equal<byte[]>(wide, OnnxExporter.Export(loaded))
    Assert.Equal<byte[]>(wide, OnnxExporter.Export loaded)
    Assert.Equal<byte[]>(wide, OnnxExporter.Export(pipeline = loaded))
    Assert.Equal<byte[]>(narrow, OnnxExporter.Export(fitted, precision = OnnxPrecision.Single))
    Assert.Equal<byte[]>(narrow, OnnxExporter.Export(loaded, precision = OnnxPrecision.Single))
    Assert.Equal<byte[]>(narrow, OnnxExporter.Export(precision = OnnxPrecision.Single, pipeline = fitted))
    Assert.Equal<byte[]>(narrow, OnnxExporter.Export(precision = OnnxPrecision.Single, pipeline = loaded))

[<Fact>]
let ``A loaded model that the graph cannot express is named`` () =
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.OrdinaryLeastSquares())

    let fitted = plan.Fit(days, rentals)
    let loaded = reload (fun file -> fitted.Save file)

    let error = Assert.Throws<NotSupportedException>(fun () -> OnnxExporter.Export(loaded) |> ignore)

    Assert.Contains("'OrdinaryLeastSquaresRegressionModel'", error.Message)
