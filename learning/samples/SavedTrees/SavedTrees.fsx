#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildTrees.fsx"
#load "../TreeReferences.fsx"

#load "../TreeStudy.fs"

open System
open System.IO
open Axiotypic.Content
open Axiotypic.MachineLearning.Trees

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

do
    // Show every digit, so that a prediction from the file can be compared exactly with one from the original fit.
    use page = new ConsoleContentWriter(Console.Out, ContentOptions(MaxDigits = Nullable()))
    page.WriteLineFormat $"The model has {model.TreeCount} trees."
    page.WriteTable(
        Seq.zip inputs predictions,
        ContentColumn("Input", fun (input, _) -> input),
        ContentColumn("Prediction", fun (_, prediction) -> prediction)
    )
