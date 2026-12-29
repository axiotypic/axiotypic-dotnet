// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module RegressionStudy

open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning

let private column (values: float[]) = Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint values.Length; 1n |]))

let inputs = column [| -1.; 0.; 1. |]
let targets = [| 1.; 4.; 4. |]
let query = column [| 2. |]

let fitRidge () =
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 3.))
    plan.Fit(inputs, targets)
