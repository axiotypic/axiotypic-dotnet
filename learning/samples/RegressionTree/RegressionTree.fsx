#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildTrees.fsx"
#load "../TreeReferences.fsx"

#load "../TreeStudy.fs"

open System
open Axiotypic.Content
open Axiotypic.MachineLearning.Trees

// The two extra rows teach the tree where to send a missing input.
let inputs = TreeStudy.column (Array.append TreeStudy.inputs [| nan; nan |])
let targets = Array.append TreeStudy.targets [| 10.; 10. |]
let tree = TreeRegressors.RegressionTree(maxLeaves = 2).Fit(inputs, targets)

let queries = [| 1.; 2.5; 4.; nan |]
let predictions = tree.Predict(TreeStudy.column queries)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"The tree has {tree.LeafCount} leaves."
    page.WriteTable(
        Seq.zip queries predictions,
        ContentColumn("Input", fun (input, _) -> input),
        ContentColumn("Prediction", fun (_, prediction) -> prediction)
    )
