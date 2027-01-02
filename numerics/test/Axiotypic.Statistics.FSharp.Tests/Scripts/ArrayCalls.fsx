// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open Axiotypic.Statistics

let counts = [| 1; 2 |]

let results =
    [
        Stats.MeanAsDouble<int>(counts)
        Stats.MeanAsDouble<int>(span = counts)
        Stats.VarianceAsDouble<int>(counts)
        Stats.VarianceAsDouble<int>(counts, Nullable 1.5)
        Stats.VarianceAsDouble<int>(counts, mean = 1.25)
        Stats.PopulationVarianceAsDouble<int>(counts)
        Stats.PopulationVarianceAsDouble<int>(counts, mean = 1.25)
    ]

if results <> [ 1.5; 1.5; 0.5; 0.5; 0.625; 0.25; 0.3125 ] then failwith $"%A{results}"
