#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildTrees.fsx"
#load "../TreeReferences.fsx"

#load "../TreeStudy.fs"

open System.Globalization
open Axiotypic.MachineLearning.Trees

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

// The two extra rows teach the tree where to send a missing input.
let inputs = TreeStudy.column (Array.append TreeStudy.inputs [| nan; nan |])
let targets = Array.append TreeStudy.targets [| 10.; 10. |]
let tree = TreeRegressors.RegressionTree(maxLeaves = 2).Fit(inputs, targets)

let predictions = tree.Predict(TreeStudy.column [| 1.; 2.5; 4.; nan |])
printfn $"Leaves {tree.LeafCount}"
printfn $"Input 1 predicts {predictions[0]:R}"
printfn $"Input 2.5 predicts {predictions[1]:R}"
printfn $"Input 4 predicts {predictions[2]:R}"
printfn $"Missing input predicts {predictions[3]:R}"
