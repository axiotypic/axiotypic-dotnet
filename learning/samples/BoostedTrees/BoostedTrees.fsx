#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildTrees.fsx"
#load "../TreeReferences.fsx"

#load "../TreeStudy.fs"

open System.Globalization

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let rows = TreeStudy.column TreeStudy.inputs
let first = (TreeStudy.fitBoosted 1).Predict(rows)
let model = TreeStudy.fitBoosted 2
let second = model.Predict(rows)

printfn $"Starting value {model.StartingValue:R}"

for i in 0 .. first.Length - 1 do
    printfn $"Input {TreeStudy.inputs[i]} after one tree {first[i]:R}, after two trees {second[i]:R}"
