#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildTrees.fsx"
#load "../TreeReferences.fsx"

#load "../TreeStudy.fs"

open System
open Axiotypic.Content

let rows = TreeStudy.column TreeStudy.inputs
let first = (TreeStudy.fitBoosted 1).Predict(rows)
let model = TreeStudy.fitBoosted 2
let second = model.Predict(rows)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"The starting value is {model.StartingValue}."
    page.WriteTable(
        Seq.zip3 TreeStudy.inputs first second,
        ContentColumn("Input", fun (input, _, _) -> input),
        ContentColumn("After one tree", fun (_, one, _) -> one),
        ContentColumn("After two trees", fun (_, _, two) -> two)
    )
