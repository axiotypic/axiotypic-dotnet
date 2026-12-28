#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildTrees.fsx"
#load "../TreeReferences.fsx"

#load "../TreeStudy.fs"

open System.Globalization
open Axiotypic.MachineLearning.Trees

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let model = TreeStudy.fitBoosted 2
let reference = TreeStudy.column TreeStudy.inputs
let inputs = [| 1.; 4. |]
let result = TreeShap.Exact(model, reference, TreeStudy.column inputs)

printfn $"Reference mean {result.BaseValue:R}"

for i in 0 .. inputs.Length - 1 do
    let change = result.GetValues(i)[0]
    printfn "Input %g contributes %+.2f, prediction %g" inputs[i] change result.Predictions[i]
