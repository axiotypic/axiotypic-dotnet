#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildLearning.fs"
#load "../LearningReferences.fsx"

#load "../RegressionStudy.fs"

open System.Globalization
open System.IO
open Axiotypic.MachineLearning

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture

let ridge =
    match fsi.CommandLineArgs[1..] with
    | [| "save"; path |] ->
        let original = RegressionStudy.fitRidge ()
        use output = new FileStream(path, FileMode.CreateNew, FileAccess.Write)
        original.Save(output)
        original
    | [| "load"; path |] ->
        use input = File.OpenRead(path)
        Pipeline.Load<RidgeRegressionModel>(input)
    | [||] ->
        use stream = new MemoryStream()
        (RegressionStudy.fitRidge ()).Save(stream)
        stream.Position <- 0L
        Pipeline.Load<RidgeRegressionModel>(stream)
    | _ -> invalidArg "args" "Use save PATH, load PATH or no arguments."

printfn $"Input scale = {ridge.Standardizer.Scales[0]:R}"
printfn $"Ridge at 2 = {ridge.Predict(RegressionStudy.query)[0]:R}"
