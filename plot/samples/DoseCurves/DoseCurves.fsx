#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../BuildModels.fs"
#load "../ModelReferences.fsx"

open System
open System.IO
open Axiotypic
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

// At each of five doses, 20 subjects were tested.
let doses = [| 0.5; 1.; 2.; 4.; 8. |]
let responses = [| 1; 4; 9; 15; 19 |]
let design = DesignMatrixBuilder().Intercept().Continuous("log dose", ReadOnlySpan(Array.map log doses)).Build()

// Both curves use the same grid. It has a position every 1/16 from the lowest dose to the highest.
let domain = Range<float>(0.5, 8.)
let sampleCount = 121

let curve (link: MeanLink) =
    let response = Response.Binomial(ReadOnlySpan responses, trials = 20)
    let line = Glm.Fit(GlmSpec.Create(design, response, link, VarianceLaw.Binomial)).GetFitOrThrow().Coefficients
    Mark.functionCurve domain sampleCount (fun dose -> link.GetMean(line[0] + line[1] * log dose))

let logit = curve MeanLink.Logit |> Mark.withKey "logit" |> Mark.withTitle "Logit"

let probit =
    curve MeanLink.Probit |> Mark.withKey "probit" |> Mark.withTitle "Probit" |> Mark.withDashes LineDashes.Dashed

let shares =
    Mark.points doses [| for count in responses -> float count / 20. |]
    |> Mark.withKey "observed"
    |> Mark.withTitle "Observed"

let figure =
    Panel.create [ logit; probit; shares ]
    |> Panel.withX (Axis.linear |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linearBetween (Range<int>(0, 1)) |> Axis.withTitle "Probability of a response")
    |> Figure.single
    |> Figure.withTitle "Two curves for the same responses"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "DoseCurves.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
