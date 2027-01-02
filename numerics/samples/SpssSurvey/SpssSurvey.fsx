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
open Axiotypic.DataFrames.Import
open Axiotypic.DataFrames.Spss

let summarize (page: ContentWriter) (survey: SpssDataset) =
    let clinic = Col.Named<string>("clinic")
    let satisfaction = Col.Named<float>("satisfaction")
    page.WriteHeading(2, "Satisfaction by clinic")
    page.Write(
        survey.Frame
            .GroupByColumns(clinic)
            .Summarize(
                Rows.Count().As("people"),
                satisfaction.CountPresent().As("answered"),
                satisfaction.Mean(MissingValueHandling.Omit).As("mean")
            )
    )

    // The file declares codes for a missing answer to this question, so there is a column of reasons.
    match survey.Variable(satisfaction).ReasonColumn with
    | null -> ()
    | name ->
        let reason = Col.Named<NaValue<string>>(name)
        let withReason = survey.Frame.FilterRows(reason.IsPresent())
        page.WriteHeading(2, "Reasons for no answer")
        page.Write(withReason.GroupByColumns(clinic, reason).Summarize(Rows.Count().As("people")))

let arguments = fsi.CommandLineArgs[1..]
let path = if arguments.Length > 0 then arguments[0] else Path.Combine(__SOURCE_DIRECTORY__, "survey.sav")

// Windows can write redirected text in an old code page, which lacks some letters.
Console.OutputEncoding <- Encoding.UTF8

try
    // Choose limits a little above the largest survey you expect, so that a wrong or hostile file stops early.
    let options = SpssOptions(MaxBytes = 100_000_000L, Limits = FrameImportOptions(MaxRows = 1_000_000))
    use file = File.OpenRead path
    let survey = SpssFrames.Read(file, options)

    use page = new ConsoleContentWriter(Console.Out)
    page.WriteHeading(2, "Answers")
    page.Write survey.Frame

    // A frame has no place for the questions and the declared codes, so the reader gives them beside it.
    page.WriteHeading(2, "Questions")
    page.WriteTable(
        survey.Variables,
        ContentColumn<SpssVariable>("Column", fun variable -> variable.Name),
        ContentColumn<SpssVariable>("Level", fun variable -> string variable.Level),
        ContentColumn<SpssVariable>(
            "Missing range",
            fun variable ->
                let range = variable.MissingRange
                if range.HasValue then $"{range.Value.Low} to {range.Value.High}" else "none"
        ),
        ContentColumn<SpssVariable>(
            "Question",
            fun variable ->
                match variable.Label with
                | null -> "none"
                | label -> label
        )
    )

    let codes =
        [
            for variable in survey.Variables do
                for code in variable.Codes do
                    variable.Name, code
        ]

    page.WriteHeading(2, "Codes")
    page.WriteTable(
        codes,
        ContentColumn<_>("Column", fun (name, _) -> name),
        ContentColumn<_>("Value", fun (_, code: SpssCode) -> string code.Value),
        ContentColumn<_>(
            "Label",
            fun (_, code) ->
                match code.Label with
                | null -> "none"
                | label -> label
        ),
        ContentColumn<_>("Missing", fun (_, code) -> if code.IsMissing then "yes" else "no")
    )

    if arguments.Length = 0 then summarize page survey
with
| :? IOException
| :? UnauthorizedAccessException
| :? InvalidDataException
| :? FrameImportException
| :? InvalidOperationException
| :? NotSupportedException
| :? ArgumentException as e ->
    use errors = new ConsoleContentWriter(Console.Error)
    errors.WriteLine $"Cannot read {Path.GetFileName path}. {e.Message}"
    exit 1
