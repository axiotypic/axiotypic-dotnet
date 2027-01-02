#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#r "../bin/Axiotypic.Core.dll"

open System
open Axiotypic
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics

// Five people gave their age in whole years. The last did not answer.
let survey =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| NaInt<int> 14; NaInt<int> 15; NaInt<int> 24; NaInt<int> 25; NaInt<int>.Na |], "age"),
        ReadOnlySeries.Create([| 31.; 40.; 40.; 52.; 47. |], "score")
    )
let age = Col.Named<NaInt<int>>("age")
let ageBand = Col.Named<NaValue<string>>("age_band")

do
    use page = new ConsoleContentWriter(Console.Out)

    // These bands start at 15, so they have no place for someone who is 14.
    let workingAges = NumericBins.FromWholeNumbers([| 15; 25; 35 |], ClosedSide.Left)
    try
        survey.WithColumn(age.Bin(ageBand, workingAges)) |> ignore
    with :? InvalidOperationException as e ->
        page.WriteLine e.Message

    // Open ends add one band below 15 and one from 35.
    let bands = NumericBins.FromWholeNumbers([| 15; 25; 35 |], ClosedSide.Left, openEnds = true)
    page.Write(survey.WithColumn(age.Bin(ageBand, bands)))

    // Use the same bands on the next survey. A band that nobody is in is still one of the categories.
    let next = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| NaInt<int> 24; NaInt<int> 41 |], "age"))
    let banded = next.WithColumn(age.Bin(ageBand, bands))
    page.Write banded
    let names = String.Join(", ", bands.Categories)
    page.WriteLineFormat $"The bands are {names}."
    let counts = String.Join(", ", banded.Column(ageBand).CategoryCounts())
    page.WriteLineFormat $"They hold {counts} people."

    // Two people scored 40, so no cut can put them in different groups. Four groups become three.
    let score = Col.Named<float>("score")
    let scoreGroup = Col.Named<NaValue<string>>("score_group")
    let groups = survey.Column(score).CreateQuantileBins(4, allowFewer = true)
    page.WriteLineFormat $"The scores give {groups.Count} groups."
    page.Write(survey.SelectColumns(score).WithColumn(score.Bin(scoreGroup, groups)))
