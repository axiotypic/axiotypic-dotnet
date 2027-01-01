#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open System.Threading
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let hits = Series.Create([| 2; 3; 4; 3; 5; 7 |], name = "hits")
let spec = Binomial(hits, 10).On(Intercept + Continuous(age, Center.Mean))

// Keep the settings that you asked for and what the solver did.
let controls = CountFitOptions(MaxIterations = 80, Tolerance = 1e-10)
let run = GeneralizedLinearModel.FitBinomial(spec, controls)

// Save the record on its own, and read it again.
let saveAndLoad (record: FitRecord) =
    use file = new MemoryStream()
    record.Save file
    file.Position <- 0L
    FitRecord.Load file

// Stop a fit. Here the token is canceled before the fit starts.
let isCanceled () =
    use source = new CancellationTokenSource()
    source.Cancel()

    try
        GeneralizedLinearModel.FitBinomial(spec, controls, source.Token) |> ignore
        false
    with :? OperationCanceledException ->
        true

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Status: {run.Record.Status}"
    page.WriteLineFormat $"Status in the file: {(saveAndLoad run.Record).Status}"
    page.WriteLineFormat $"Slope: {run.GetFitOrThrow().Coefficients[1]:F3}"

    if isCanceled () then page.WriteLine "The fit was canceled"
