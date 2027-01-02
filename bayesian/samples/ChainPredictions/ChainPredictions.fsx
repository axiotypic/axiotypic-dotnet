#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../Gallery/BuildPlot.fs"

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
open System.Globalization
open System.IO
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Plot
open Axiotypic.Drawing
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Plot

// The tests stage the fixed two-chain record beside the program.
let readFit () =
    let staged = Path.Combine(__SOURCE_DIRECTORY__, "shifted.json")
    let path =
        if File.Exists staged then
            staged
        else
            Path.Combine(
                __SOURCE_DIRECTORY__,
                "../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/netmc/shifted.json"
            )
    use input = File.OpenRead path
    ImportedPosterior.FromNetMC(input, PhiloxStreams.Scheme)

let fit = readFit ()
let batch = fit.BeginUpdate()
let mean = 2. * batch.Fitted "level" + 1.
batch.Outcome("next", Normal(mean, Expr.FromDouble 1.), 1)
let next = (batch.PredictExpectedResponse fit).Quantities |> Seq.exactlyOne
let trace = fit.Trace next

// The table and the check are available without the plotting project.
do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Expected response {trace.Quantity.Name} at each retained transition"
    page.WriteTable(
        trace.Rows,
        ContentColumn("Chain", _.Chain),
        ContentColumn("Retained draw", _.Draw),
        ContentColumn("Expected response", _.Value),
        ContentColumn("Diverged", fun row -> if row.Diverged then "yes" else "no"),
        ContentColumn("Energy", fun row -> if row.Energy.HasValue then box row.Energy.Value else "unavailable"),
        ContentColumn(
            "Termination",
            fun row -> if row.Termination.HasValue then box row.Termination.Value else "unavailable"
        )
    )
    page.Write trace.Check

let save directory =
    let folder = Directory.CreateDirectory(directory)
    use output = File.Create(Path.Combine(folder.FullName, "ChainPredictions.svg"))
    let style = Figure.CreateDefaultTextStyle(14.)
    let layout = BayesPlots.Trace(trace).Layout(SizeD(800., 560.), style, CultureInfo.InvariantCulture)
    layout.WriteSvg(output)

save (defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
