#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildTrees.fsx"
#load "../TreeReferences.fsx"

#load "../TreeStudy.fs"

open System.Globalization
open System.IO
open Axiotypic.MachineLearning.Trees

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

let model =
    match fsi.CommandLineArgs[1..] with
    | [| "save"; path |] ->
        let original = TreeStudy.fitBoosted 2
        use output = new FileStream(path, FileMode.CreateNew, FileAccess.Write)
        original.Save(output)
        original
    | [| "load"; path |] ->
        use input = File.OpenRead(path)
        BoostedTreesRegressionModel.Load(input)
    | [||] ->
        use stream = new MemoryStream()
        (TreeStudy.fitBoosted 2).Save(stream)
        stream.Position <- 0L
        BoostedTreesRegressionModel.Load(stream)
    | _ -> invalidArg "args" "Use save PATH, load PATH or no arguments."

let inputs = [| 1.5; 2.5; 3.5 |]
let predictions = model.Predict(TreeStudy.column inputs)
printfn $"Trees {model.TreeCount}"

for i in 0 .. inputs.Length - 1 do
    printfn $"Input {inputs[i]} predicts {predictions[i]:R}"
