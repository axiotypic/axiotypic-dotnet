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
#r "Axiotypic.DataFrames.Spss.dll"

open System
open System.IO
open System.Text
open Axiotypic
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Spss
open Axiotypic.Numerics

// Four invented replies. The third person did not answer the first question, and nobody noted why.
let satisfaction = Col.Named<float>("satisfaction")
let wait = Col.Named<NaInt<int>>("wait")
let visit = Col.Named<NaValue<DateOnly>>("visit")
let none = NaValue<string>.Na
let frame =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "P01"; "P02"; "P03"; "P04" |], "respondent"),
        ReadOnlySeries.Create([| 5.; nan; nan; 2. |], satisfaction.Name),
        ReadOnlySeries.Create([| none; NaValue<string>.op_Implicit "Don't know"; none; none |], "satisfaction_reason"),
        ReadOnlySeries.Create([| NaInt<int> 12; NaInt<int> 30; NaInt<int> 45; NaInt<int>.Na |], wait.Name),
        ReadOnlySeries.Create(
            [| DateOnly(2024, 2, 29); DateOnly(2024, 3, 1); DateOnly(2024, 3, 2); DateOnly(2024, 3, 4) |],
            visit.Name
        )
    )

// Describe what a frame cannot hold. A column without a description keeps only its name and values.
let survey =
    SpssDataset(
        frame,
        [
            SpssVariable(
                satisfaction.Name,
                Label = "How satisfied were you with your visit?",
                Level = SpssMeasurementLevel.Ordinal,
                Format = "F2.0",
                Codes =
                    [
                        SpssCode(1, "Very poor")
                        SpssCode(5, "Very good")
                        SpssCode(98, "Don't know", isMissing = true)
                        SpssCode(99, "Refused", isMissing = true)
                    ],
                ReasonColumn = "satisfaction_reason"
            )
            SpssVariable(wait.Name, Label = "How many minutes did you wait?", Level = SpssMeasurementLevel.Scale)
        ],
        label = "Clinic survey"
    )

// Windows can write redirected text in an old code page, which lacks some letters.
Console.OutputEncoding <- Encoding.UTF8
let arguments = fsi.CommandLineArgs[1..]

do
    use page = new ConsoleContentWriter(Console.Out)

    // With a path, the program leaves a file that SPSS can open.
    use file: Stream = if arguments.Length > 0 then File.Create arguments[0] else new MemoryStream()
    SpssFrames.Write(file, survey)
    file.Position <- 0L
    page.WriteHeading(2, "The file, read again")
    let copy = SpssFrames.Read file
    page.Write copy.Frame

    // The file holds the number 98 for the reason "Don't know", as SPSS expects.
    file.Position <- 0L
    let codes =
        SpssFrames.Read(file, SpssOptions(MissingCodeHandling = SpssMissingCodeHandling.Keep)).Frame.Column satisfaction
    page.WriteLine $"""Satisfaction in the file: {String.Join(", ", codes)}"""

    // Filter the rows, and the questions, codes and reasons stay with them.
    let early = copy.WithFrame(copy.Frame.FilterRows(visit.Matches(fun day -> day.Value.Month = 2)))
    page.WriteLine $"{early.Frame.RowCount} visit in February. The question was: {early.Variable(satisfaction).Label}"

    // The check comes before the first byte, so nothing is written here.
    try
        SpssFrames.Write(Stream.Null, SpssDataset(frame.RenameColumn(wait, "wait (minutes)")))
    with :? ArgumentException as error ->
        page.WriteLine error.Message
