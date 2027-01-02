#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "BuildLibraries.fs"
#load "../References.fsx"

#r "Axiotypic.Causal.dll"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Core.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"
#r "Axiotypic.Statistics.Modeling.dll"
#r "Axiotypic.Statistics.Regression.dll"
#r "Axiotypic.Drawing.dll"
#r "Axiotypic.Typography.dll"
#r "Axiotypic.Plot.dll"

open System
open System.IO
open Axiotypic.Causal
open Axiotypic.Content
open Axiotypic.Drawing
open Axiotypic.DataFrames
open Axiotypic.Statistics.Regression
open Axiotypic.Plot
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let distance = Series.Create([| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8. |], name = "Kilometers")
let time = Series.Create([| 9.; 10.; 12.; 19.; 22.; 21.; 25.; 30. |], name = "Minutes")
let trips = DataFrame()
trips.Add distance
trips.Add time
let fit = GeneralizedLinearModel.FitGaussian(Gaussian(time).On(Intercept + Effect distance)).GetFitOrThrow()

// The trips are in distance order, so joining the fitted values draws the regression line.
let line =
    Mark.Line(Column.FromSeries(distance), Column.Copy(fit.FittedValues)).WithColor(Rgba32(180uy, 60uy, 0uy, 255uy))

let panel =
    Plots
        .Points(distance, time)
        .Add(line)
        .WithX(Axis.Linear().WithTitle("Distance (km)"))
        .WithY(Axis.Linear().WithTitle("Time (minutes)"))

let description = "Trip times rise with distance, but the 6 km ride took less time than the 5 km ride."

let figure = Figure.Single(panel).WithDescription(description)
let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/trip-times")

do
    use output = new StreamWriter(Path.Combine(directory.FullName, "_trip-times.md"), NewLine = "\n")
    use page =
        new MarkdownContentWriter(output, ContentOptions(MaxDigits = 5), Images = ImageFolder(directory.FullName, ""))
    page.Write(trips)
    page.WriteBlock(
        ImageBlock(description, ImageSource.Svg(fun stream -> figure.WriteSvg(stream)), Title = "Time by distance")
    )
    page.Write(fit)

let builder = DagBuilder()
let route = builder.AddObservedVariable "Route"
let kilometers = builder.AddObservedVariable "Distance"
let minutes = builder.AddObservedVariable "Time"
builder.AddArrow(route, kilometers)
builder.AddArrow(route, minutes)
builder.AddArrow(kilometers, minutes)
let graph = builder.Build()

// Keep the graph's escaped labels and its fallback list. Only the opening fence differs in Quarto.
let formatters =
    ContentFormatters.Empty.With<Dag>(fun dag options ->
        let content = options.GetContent dag
        match List.ofSeq content.Blocks with
        | [ :? RawBlock as diagram ] ->
            let markup = diagram.Markup.Replace("```mermaid\n", "```{mermaid}\n", StringComparison.Ordinal)
            RichContent.Create(RawBlock(diagram.MediaType, markup, diagram.Otherwise))
        | _ -> content)

let markdown = MarkdownContentWriter.Render(graph, ContentOptions(Formatters = formatters))
File.WriteAllText(Path.Combine(directory.FullName, "_route.md"), markdown)
