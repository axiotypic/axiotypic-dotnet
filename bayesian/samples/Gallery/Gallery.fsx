#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "BuildPlot.fs"

#I "../bin"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Content.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"
#r "Axiotypic.Statistics.Modeling.dll"
#r "Axiotypic.Statistics.Bayesian.dll"
#r "Axiotypic.Drawing.dll"
#r "Axiotypic.Typography.dll"
#r "Axiotypic.Plot.dll"
#r "Axiotypic.Statistics.Bayesian.Plot.dll"

open System
open System.Collections.Generic
open System.Globalization
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Plot
open Axiotypic.Drawing
open Axiotypic.Plot

let directory = fsi.CommandLineArgs |> Array.tryItem 1 |> Option.defaultValue "artifacts/plots"
Directory.CreateDirectory(directory) |> ignore

let save name height (figure: Figure) =
    let path = Path.Combine(directory, name + ".svg")
    use stream = File.Create path
    let style = Figure.DefaultTextStyle(14.)
    let layout = figure.Layout(SizeD(864., height), style, CultureInfo.InvariantCulture)
    layout.WriteSvg(stream)
    printfn "%s" path
    printfn "%O" figure

// One synthetic reading on each of 50 days.
let readings =
    [|
        -1.5
        -2.4
        -1.6
        -0.4
        -1.9
        -0.8
        -1.4
        -2.3
        -1.3
        -0.7
        -0.1
        -2.0
        -1.4
        -0.6
        -1.8
        -0.2
        -0.8
        -0.1
        0.4
        -1.3
        0.9
        -0.3
        0.5
        -0.9
        -0.5
        0.0
        1.1
        0.1
        -0.7
        2.1
        -0.1
        1.0
        -0.8
        0.5
        1.4
        0.3
        1.7
        0.6
        2.2
        0.9
        1.4
        0.1
        1.6
        2.8
        1.1
        1.9
        0.5
        2.3
        2.1
        1.3
    |]

let fit (noise: float) =
    let model = Model()
    let days = Array.init readings.Length (fun i -> (float i - 24.5) / 25.)
    let time = Expr.Constant(ReadOnlySpan<float> days)
    let center = model.Parameter("center", Normal(0., 2.))
    let slope = model.Parameter("slope", Normal(0., 2.))
    let trend = model.Deterministic("trend", center + slope * time)
    model.Observe("reading", Normal(trend, Expr.FromDouble noise), readings)
    let draws = model.Sample(NutsOptions(689UL, Chains = 4, Warmup = 250, Draws = 250))
    model, draws

let score (model: Model, draws: Posterior) = model.LogLikelihood(draws, "reading").Waic()
let model, draws = fit 0.8
let predictions = model.CheckPredictions(draws, "reading", 690UL)
let scores = Dictionary<string, PredictiveScore>(StringComparer.Ordinal)
scores.Add("Moderate noise", score (model, draws))
scores.Add("Low noise", score (fit 0.4))
scores.Add("High noise", score (fit 1.6))

let slope = draws.Quantities |> Seq.filter (fun q -> q.Name = "slope")
let trend = draws.Quantities |> Seq.filter (fun q -> q.Variable.Name = "trend")

BayesPlots.Rank(slope) |> save "rank" 540.
BayesPlots.Forest(trend) |> save "forest" 1350.
BayesPlots.Compare(ModelRanking.Create(scores)) |> save "compare" 320.
BayesPlots.Densities(predictions) |> save "densities" 540.
BayesPlots.Pit(predictions, 691UL) |> save "pit" 540.
