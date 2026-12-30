#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "BuildLibraries.fs"
#load "../References.fsx"

#r "Axiotypic.DataFrames.Import.dll"
#r "Axiotypic.DataFrames.Csv.dll"

open System
open System.IO
open System.Text
open System.Threading
open Axiotypic.Content
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.DataFrames.Import
open Axiotypic.DataFrames.Csv

let batchSize = if fsi.CommandLineArgs.Length = 1 then 2 else int fsi.CommandLineArgs[1]
let caseId = Col.Named<string>("case")
let hours = Col.Named<float>("hours")
let site = Col.Named<string>("site")

// Learn the mean, scale, site levels and coefficients once.
let training =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; 2.; 0.; 2.; nan |], "hours"),
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| 5.; 8.; 6.; 7.; 6. |], "score")
    )

let features = Features.Combine(hours.ImputeMean().Standardize(), site.Trim().Treatment(reference = "A"))
let fitted = features.Then(Regressors.Ridge(penalty = 1.)).Fit(training, Col.Named<float>("score"))

// With two rows per batch, the last batch has no observed hours. It still uses the training mean.
let predict (ct: CancellationToken) =
    task {
        let schema = FrameSchema.Create(caseId, site, hours.NullAs(nan))
        let options = CsvOptions.Invariant.WithMissingTokens(hours, "")
        let csv = "case,site,hours\n006, A ,\n007,B,2\n008,A,"
        use page = new ConsoleContentWriter(Console.Out, ContentOptions(MaxDigits = Nullable()))
        use input = new MemoryStream(Encoding.UTF8.GetBytes(csv))
        use batches = CsvFrames.ReadBatchesAsync(input, schema, batchSize, options, ct).GetAsyncEnumerator(ct)
        while! batches.MoveNextAsync() do
            let batch = batches.Current
            // Write this batch before reading the next one, so that only one is in memory.
            page.WriteTable(
                Seq.zip (batch.Column caseId) (fitted.Predict batch),
                ContentColumn("Case", fun (case, _) -> case),
                ContentColumn("Predicted score", fun (_, score) -> score)
            )
    }

(predict CancellationToken.None).GetAwaiter().GetResult()
