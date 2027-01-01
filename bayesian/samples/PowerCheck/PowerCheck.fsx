#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#load "BuildPowerCheck.fs"
#I "../bin"
#r "PowerCheck.dll"

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.Samples.Planning

let analysis (difference: float) (noise: float) (priorSd: float) =
    bayes {
        let! gain = parameter "gain" (normal 0. priorSd)
        do! observeValues "difference" (normal gain noise) [| difference |]
    }
    |> build

let status = PowerExample.Run(fsi.CommandLineArgs[1..], Func<float, float, float, Model>(analysis))
if status <> 0 then exit status
