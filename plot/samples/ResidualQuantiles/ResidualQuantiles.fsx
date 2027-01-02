#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../BuildModels.fs"
#load "../ModelReferences.fsx"

open System.IO
open Axiotypic
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling.Tables

// Defects on four machines over five days. The last axis varies fastest.
let machines = [| "A"; "B"; "C"; "D" |]
let days = [| "Mon"; "Tue"; "Wed"; "Thu"; "Fri" |]
let machine = TableAxis.Create("machine", machines)
let day = TableAxis.Create("day", days)
let counts = [| 19L; 24L; 17L; 22L; 21L; 14L; 18L; 15L; 20L; 12L; 25L; 23L; 28L; 21L; 43L; 16L; 13L; 19L; 17L; 15L |]
let table = CountTable.Create([| machine; day |], counts)

// Fit an effect of each machine and each day, with no interaction.
let terms = GeneratorSet.Maximal(Generator.Of machine, Generator.Of day)

let fit =
    match LogLinear.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.Poisson)) with
    | :? TableFitResult.Regular as regular -> regular.Fit
    | _ -> failwith "The table has no regular fit."

let residuals = [| for cell in TableDiagnostics.From(fit).Series -> cell.AdjustedResidual |]
let cells = Mark.qqPlot NormalDistribution.Standard residuals |> Mark.withKey "cells"

// Each rank keeps the index of its cell. Name the cells whose residual is beyond 2.
let ranks = (cells |> Panel.single |> Figure.single).Prepare().GetTable "cells"
let observed = Seq.toArray (ranks.Values<float> "observed")

let name rank residual : string | null =
    let levels = table.GetCoordinates(ranks.SourceRows[rank][0])
    if abs residual > 2. then $"{machines[levels[0]]}, {days[levels[1]]}" else null

let labels =
    Mark.text (Seq.toArray (ranks.Values<float> "theoretical")) observed (Array.mapi name observed)
    |> Mark.withTextPlacement TextPlacement.Left 6.
    |> Mark.withKey "names"

let equal =
    Mark.line [| -3; 3 |] [| -3; 3 |]
    |> Mark.withKey "equal"
    |> Mark.withDashes LineDashes.Dashed
    |> Mark.withOpacity 0.5

let figure =
    Panel.create [ equal; cells; labels ]
    |> Panel.withX (Axis.linearBetween (Range<int>(-3, 3)) |> Axis.withTitle "Standard normal quantile")
    |> Panel.withY (Axis.linearBetween (Range<int>(-3, 3)) |> Axis.withTitle "Adjusted residual")
    |> Figure.single
    |> Figure.withTitle "Residuals of defects by machine and day"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "ResidualQuantiles.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
