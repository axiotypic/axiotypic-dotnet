#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#load "../AttendanceStudy.fs"

open System
open System.IO
open Axiotypic.Content
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames

let fitted =
    match fsi.CommandLineArgs[1..] with
    | [| "save"; path |] ->
        let original = AttendanceStudy.fitRidge ()
        use output = new FileStream(path, FileMode.CreateNew, FileAccess.Write)
        original.Save(output)
        original
    | [| "load"; path |] ->
        use input = File.OpenRead(path)
        FittedFrameRidge.Load(input)
    | [||] ->
        use stream = new MemoryStream()
        (AttendanceStudy.fitRidge ()).Save(stream)
        stream.Position <- 0L
        FittedFrameRidge.Load(stream)
    | _ -> invalidArg "args" "Use save PATH, load PATH or no arguments."

// Only the two predictors are needed. Their order can change.
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " A "; "B" |], "site"),
        ReadOnlySeries.Create([| nan; 2. |], "hours")
    )

let names = [ "Site A, hours missing"; "Site B, two hours" ]

do
    // Show every digit, so that a prediction from the file can be compared exactly with one from the original fit.
    use page = new ConsoleContentWriter(Console.Out, ContentOptions(MaxDigits = Nullable()))
    page.WriteTable(
        Seq.zip names (fitted.Predict visits),
        ContentColumn("Visit", fun (visit, _) -> visit),
        ContentColumn("Predicted score", fun (_, score) -> score)
    )
