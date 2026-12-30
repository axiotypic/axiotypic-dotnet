// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module RegressionStudy

open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning

// One feature per row. The two lengths are the number of observations and the number of features.
let private column (values: float[]) = Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint values.Length; 1n |]))

/// The three training inputs as a 3 × 1 tensor. Both fits supply their own intercept.
let inputs = column [| -1.; 0.; 1. |]

/// One observed value for each row of inputs, in the same order.
let targets = [| 1.; 4.; 4. |]

/// One new observation in the original units, with the same column layout as the training data.
let query = column [| 2. |]

/// Learn the training scale and fit a line to the standardized inputs. Their squares sum to 3.
/// Adding a penalty of 3 to that sum halves the least squares slope, leaving the intercept at 3.
/// The returned pipeline applies the training scale to each new row before predicting.
let fitRidge () =
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 3.))
    plan.Fit(inputs, targets)
