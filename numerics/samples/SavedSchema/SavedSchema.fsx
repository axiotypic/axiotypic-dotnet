#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling

let save (schema: DesignSchema) path =
    use file = File.Create path
    schema.Save file

let load path =
    use file = File.OpenRead path
    DesignSchema.Load file

let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "A"; "B" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B" |], name = "group", categories = levels)
let schema = DesignMatrixBuilder().Intercept().Continuous(age, Center.Mean).Categorical(group).Build().Schema

let folder = Directory.CreateTempSubdirectory()

try
    let path = Path.Combine(folder.FullName, "model.schema")
    save schema path
    let loaded = load path

    // The loaded schema subtracts the mean age of the training rows, which is 10.
    let frame = DataFrame()
    frame.Add(Series.Create([| 12. |], name = "age"))
    frame.Add(Series.Create([| "B" |], name = "group"))
    let before = schema.Transform(frame).RowSpan(0).ToArray()
    let later = loaded.Transform(frame).RowSpan(0).ToArray()
    printfn "Columns: %s" (String.Join(", ", loaded.Columns))
    printfn "B at age 12: %s" (String.Join(", ", later))
    printfn $"Same as before: {before = later}"
    printfn $"Training data in the file: {loaded.TrainingData}"
finally
    folder.Delete(recursive = true)
