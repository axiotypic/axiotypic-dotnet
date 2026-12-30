#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Statistics.Modeling

// Each row stands for several people, and its value is the mean of several measurements.
let frequency = ObservationWeights.Frequency(ReadOnlySpan [| 30; 10; 20; 20 |])
let precision = ObservationWeights.Precision(ReadOnlySpan [| 1.; 4.; 2.; 2. |])
let both = ObservationWeights.Combine(frequency, precision)

printfn $"Rows: {both.Count}"
printfn "Frequencies: %s" (String.Join(", ", both.Frequencies.ToArray()))
printfn "Precisions: %s" (String.Join(", ", both.Precisions.ToArray()))
