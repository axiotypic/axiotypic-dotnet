#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildTrees.fsx"
#load "../TreeReferences.fsx"

#load "../TreeStudy.fs"

open System
open Axiotypic.Content
open Axiotypic.MachineLearning.Trees

let model = TreeStudy.fitBoosted 2
let reference = TreeStudy.column TreeStudy.inputs
let inputs = [| 1.; 4. |]
let result = TreeShap.Exact(model, reference, TreeStudy.column inputs)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"The reference mean is {result.BaseValue}."
    page.WriteTable(
        seq { 0 .. inputs.Length - 1 },
        ContentColumn("Input", fun i -> inputs[i]),
        ContentColumn("Contribution", (fun i -> result.GetValues(i)[0]), Format = "+0.00;-0.00;0.00"),
        ContentColumn("Prediction", fun i -> result.Predictions[i])
    )
