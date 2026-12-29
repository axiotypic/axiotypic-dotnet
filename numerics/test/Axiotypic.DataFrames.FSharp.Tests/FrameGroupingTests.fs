// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.FrameGroupingTests

open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.DataFrames.FSharp
open Xunit

let private site = Col.Named<string>("site")
let private hours = Col.Named<float>("hours")

let private attendance (durations: float array) =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create<float>(durations, "hours")
    )

let private summarize visits =
    visits
    |> Frame.selectColumns [ site; hours ]
    |> Frame.withColumn (site.Trim())
    |> Frame.groupByColumns [ site ]
    |> Frame.summarize
        [
            Rows.Count().As("participants")
            hours.CountPresent().As("recorded")
            hours.Mean(Missing.Omit).As("mean_hours")
        ]

[<Fact>]
let ``group before omitting missing durations to keep every participant`` () =
    let frame = attendance [| 0.; 2.; 0.; 2.; nan |]
    let result = summarize frame
    let profile = frame |> Frame.withColumn (site.Trim()) |> Frame.profile
    Assert.Equal(2, profile[0].DistinctCount)
    Assert.Equal(1, profile[1].MissingCount)
    Assert.Equal(4, profile[1].PresentCount)
    Assert.Equal<string>([| "A"; "B" |], result.Column(site))
    Assert.Equal<int>([| 3; 2 |], result.Column<int>("participants"))
    Assert.Equal<int>([| 2; 2 |], result.Column<int>("recorded"))
    Assert.Equal<float>([| 1.; 1. |], result.Column<float>("mean_hours"))
    Assert.Equal(" A ", frame.Column(site)[0])
    let emptyB = attendance [| 0.; nan; nan; 2.; nan |] |> summarize
    Assert.Equal(2, emptyB.Column<int>("participants")[1])
    Assert.Equal(0, emptyB.Column<int>("recorded")[1])
    Assert.True(Double.IsNaN(emptyB.Column<float>("mean_hours")[1]))

[<Fact>]
let ``character keys support counting but numeric operations require a numeric column`` () =
    let code = Col.Named<char>("code")
    let data = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 'A'; 'C'; 'A' |], "code"))
    let counts = data |> Frame.groupByColumns [ code ] |> Frame.summarize [ Rows.Count() ]
    Assert.Equal<int>([| 2; 1 |], counts.Column<int>("count"))
    Assert.Throws<ArgumentException>("column", fun () -> code.Mean() |> ignore) |> ignore
    Assert.Throws<ArgumentException>("column", fun () -> code.ConvertChecked(hours) |> ignore) |> ignore

[<Fact>]
let ``a selection of duplicate rows also selects source identifiers`` () =
    let data = attendance [| 0.; 2.; 2.; 0.; nan |] |> Frame.withColumn (site.Trim())
    let groups = data |> Frame.groupByColumns [ site; hours ]
    Assert.True(groups.HasDuplicates)
    let repeated = groups |> Frame.duplicateRows
    Assert.Equal<int>([| 0; 3; 4 |], (data |> Frame.groupByColumns [ site ] |> Frame.members 0).Indices)
    Assert.Equal<int>([| 0; 1; 2; 3 |], repeated.Indices)
    let source = [| "001"; "002"; "003"; "004"; "005" |]
    Assert.Equal<string>([| "001"; "002"; "003"; "004" |], repeated.Apply(source))
    let last = data |> Frame.distinctRows DuplicateRetention.Last [ site ]
    Assert.True(Double.IsNaN(last.Column(hours)[0]))
    Assert.Equal(2., last.Column(hours)[1])

[<Fact>]
let ``filling recoding sorting and checked conversion compose with existing frame operations`` () =
    let data = attendance [| 0.; 2.; 0.; 2.; nan |]
    let whole = Col.Named<int>("whole_hours")
    let changed =
        data
        |> Frame.withColumn (site.Trim())
        |> Frame.withColumn (site.Recode(readOnlyDict [ ("A", "Alpha") ]))
        |> Frame.withColumn (hours.FillMissing(3.))
        |> Frame.withColumn (hours.ConvertChecked(whole))
        |> Frame.sortRows [ whole.Descending(MissingPlacement.Last) ]
    Assert.Equal<int>([| 3; 2; 2; 0; 0 |], changed.Column(whole))
    Assert.Equal<string>([| "Alpha"; "B"; "Alpha"; "Alpha"; "B" |], changed.Column(site))
    let kept = data |> Frame.dropMissing [ hours ]
    Assert.Equal(4, kept.RowCount)

[<Fact>]
let ``decimal means propagate missing fees by default and never replace them with zero`` () =
    let fee = Col.Named<NaValue<decimal>>("fee")
    let amounts = [| NaValue<decimal>.op_Implicit 12.50M; NaValue<decimal>.Na |]
    let data =
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "A"; "A" |], "site"), ReadOnlySeries.Create(amounts, "fee"))
    let result =
        data
        |> Frame.groupByColumns [ site ]
        |> Frame.summarize [ fee.Mean().As("all"); fee.Mean(Missing.Omit).As("known") ]
    let all = result.Column<NaValue<decimal>>("all")
    let known = result.Column<NaValue<decimal>>("known")
    Assert.False(all[0].HasValue)
    Assert.Equal(12.50M, known[0].Value)
