#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#load "Networks.fs"

open System
open Axiotypic.Content
open Networks

let networks =
    [ "Chain", chain, 82501; "Fork", fork, 82502; "Collider", collider, 82503; "Cancellation", cancellation, 82504 ]

// Drop rounding errors, and the sign that they can leave on a zero.
let rounded (value: float) = Math.Round(value, 12) + 0.

let dependence =
    [
        for name, network, _ in networks do
            {|
                Name = name
                Before = joint network |> covarianceOf "X" "Y" |> rounded
                Blocked = network |> separates "X" "Y" []
                After = joint network |> given "M" 1. |> covarianceOf "X" "Y" |> rounded
                BlockedByM = network |> separates "X" "Y" [ "M" ]
            |}
    ]

let cases =
    [
        for name, joint in
            [
                "Know nothing", joint fork
                "Observe X = 3", joint fork |> given "X" 3.
                "Set X to 3", fork |> set "X" 3. |> joint
            ] do
            {| Name = name; Mean = rounded (meanOf "Y" joint); Variance = rounded (covarianceOf "Y" "Y" joint) |}
    ]

let simulations =
    [
        for name, network, seed in networks do
            let struct (mean, covariance) = joint network |> largestErrors (draw 262_144 seed network)
            {| Name = name; Seed = seed; Mean = mean; Covariance = covariance |}
    ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteHeading(1, "Does knowing M change what X tells us about Y?")
    page.WriteTable(
        dependence,
        ContentColumn("Network", fun row -> box row.Name),
        ContentColumn("Cov(X, Y)", fun row -> box row.Before),
        ContentColumn("Blocked", fun row -> box row.Blocked),
        ContentColumn("Cov(X, Y | M)", fun row -> box row.After),
        ContentColumn("Blocked by M", fun row -> box row.BlockedByM)
    )
    page.WriteHeading(1, "What happens to Y in the fork?")
    page.WriteTable(
        cases,
        ContentColumn("Case", fun row -> box row.Name),
        ContentColumn("Mean of Y", fun row -> box row.Mean),
        ContentColumn("Variance of Y", fun row -> box row.Variance)
    )
    page.WriteHeading(1, "How far are 262,144 draws from the exact answers?")
    page.WriteTable(
        simulations,
        ContentColumn("Network", fun row -> box row.Name),
        ContentColumn("Seed", (fun row -> box row.Seed), Format = "D"),
        ContentColumn("Mean error", (fun row -> box row.Mean), Format = "F6"),
        ContentColumn("Covariance error", (fun row -> box row.Covariance), Format = "F6")
    )
