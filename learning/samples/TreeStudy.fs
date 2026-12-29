// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module TreeStudy

open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.Trees

let inputs = [| 1.; 2.; 3.; 4. |]
let targets = [| 0.; 0.; 10.; 10. |]

// One row per observation, with a single feature.
let column (values: float[]) = Tensor.Create(values, ReadOnlySpan<nativeint>([| nativeint values.Length; 1n |]))

let fitBoosted trees =
    let tree = TreeRegressors.RegressionTree(maxLeaves = 2)
    let plan = TreeRegressors.BoostedTrees(trees = trees, learningRate = 0.5, tree = tree)
    plan.Fit(column inputs, targets)
