#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling

let show (values: float array) = String.Join(", ", values)

// Nine students in three groups. Let the slope of age differ by group.
let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "C"; "A"; "B" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)

let design =
    DesignMatrixBuilder().Intercept().Continuous(age, Center.Mean).Categorical(group).Interaction(age, group).Build()

let schema = design.Schema

for column in schema.Columns do
    printfn $"Column {column.Index}: {column.DisplayName}"

let interaction = schema.Interaction("age", "group")
let columns = String.Join(" and ", interaction.ColumnIndices)
printfn $"The interaction has columns {columns}."
printfn $"Group B at age 12: {show (design.RowSpan(5).ToArray())}"

// Encode two new students with the rules learned from the nine. The new frame needs only the predictors.
let frame = DataFrame()
frame.Add(Series.Create([| "A"; "B" |], name = "group"))
frame.Add(Series.Create([| 12.; 12. |], name = "age"))
let prediction = schema.Transform frame
printfn $"A new student in B: {show (prediction.RowSpan(1).ToArray())}"

// Write the same rows into your own storage, here with two unused entries at the end of each row.
let fill () =
    let buffer = Array.zeroCreate<float> 16
    let destination = TensorSpan<float>(buffer, ReadOnlySpan [| 2n; 6n |], ReadOnlySpan [| 8n; 1n |])
    schema.TransformInto(frame, destination)
    buffer

printfn $"The buffer: {show (fill ())}"
