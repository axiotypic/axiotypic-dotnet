#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "BuildLibraries.fs"

#I "../bin"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Core.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Content.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.DataFrames.Import.dll"

open System
open System.Globalization
open System.IO
open System.Text
open System.Threading
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Axiotypic.Numerics

// The positions come from the table in the README. The reader leaves out what no field covers, from position 16.
let born = Col.Named<DateOnly>("born")
let year = Col.Named<int>("year")
let age = Col.Named<NaInt<int>>("mother_age")
let sex = Col.Named<string>("sex")
let weight = Col.Named<NaInt<int>>("weight_g")
let parseDate text = DateOnly.ParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture)
let layout =
    FixedWidthLayout
        .Create(recordLength = 24)
        .Field(born.Import().ConvertFrom<string>(parseDate), 1, 8)
        .OverlappingField(year, 1, 4)
        .Field(age, 9, 2, "99")
        .Field(sex.WithCategories(ReadOnlyCategorySet<string>([| "F"; "M" |], ordered = true)), 11, 1)
        .Field(weight, 12, 4, "9999")

let arguments = fsi.CommandLineArgs |> Array.skip 1
let path = if arguments.Length > 0 then arguments[0] else Path.Combine(__SOURCE_DIRECTORY__, "births.txt")

// Each batch is a frame of its own. Keep only the totals, so that memory does not grow with the file.
let readBatches (page: ContentWriter) =
    task {
        use file = File.OpenRead path
        let batches = FixedWidthFrames.ReadBatchesAsync(file, layout, 2, CancellationToken.None)
        use batch = batches.GetAsyncEnumerator()
        let mutable births = 0
        let mutable weighed = 0
        let mutable grams = 0L
        while! batch.MoveNextAsync() do
            page.Write batch.Current
            births <- births + batch.Current.RowCount
            for value in batch.Current.Column weight do
                if not value.IsNa then
                    weighed <- weighed + 1
                    grams <- grams + int64 (NaInt<int>.op_Explicit value: int)
        return births, weighed, float grams / float weighed
    }

do
    use page = new ConsoleContentWriter(Console.Out)
    let births, weighed, mean = (readBatches page).GetAwaiter().GetResult()
    page.WriteLineFormat $"{weighed} of {births} births have a weight. The mean is {mean} g."

    // The letter O takes the place of a zero in the second record, and the last record is cut short.
    let damaged = "2024010429F3420  A000001\n2024022931M31O5  A000002\n2024031799F28"
    use text = new MemoryStream(Encoding.ASCII.GetBytes damaged)
    let report = FixedWidthFrames.ReadWithReport(text, layout)
    page.WriteLineFormat $"{report.AcceptedCount} of {report.RecordCount} records can be read."
    for issue in report.Issues do
        page.WriteLineFormat
            $"Line {issue.StartLine.Value}, {issue.Column} at position {issue.Position.Value}: {issue.Reason}"
