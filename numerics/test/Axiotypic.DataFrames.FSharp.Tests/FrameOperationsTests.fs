// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.FrameOperationsTests

open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Xunit

[<Fact>]
let ``a reusable rule binds to the current column and rejects a changed type before evaluating`` () =
    let id = Col.Named<int>("id")
    let frame = DataFrame.Create(Series.Create([| 1; 2 |], "id"))
    let mutable calls = 0
    let even =
        id.Matches(fun value ->
            calls <- calls + 1
            value % 2 = 0)
    let first = frame |> Frame.selectRows even
    frame["id"] <- Series.Create([| 4; 5 |])
    let second = frame |> Frame.selectRows even
    Assert.Equal<int>([| 1 |], first.Indices)
    Assert.Equal<int>([| 0 |], second.Indices)
    frame["id"] <- Series.Create([| 4.; 5. |])
    Assert.Throws<ArgumentException>("frame", fun () -> frame |> Frame.filterRows even |> ignore) |> ignore
    Assert.Equal(4, calls)

[<Fact>]
let ``project mixed columns and compute values from the preceding result`` () =
    let site = Col.Named<string>("site")
    let hours = Col.Named<float>("hours")
    let input = DataFrame.Create(Series.Create([| 2.; 1. |], "hours"), Series.Create([| "A"; "B" |], "site"))
    let chosen = input |> Frame.selectColumns [ site; hours ]
    Assert.Equal("site", chosen[0].Name)
    let result =
        chosen
        |> Frame.withColumn (hours.Map(fun h -> h + 1.))
        |> Frame.withColumn (hours.Map("minutes", fun h -> int (60. * h)))
        |> Frame.dropColumns [ hours ]
        |> Frame.renameColumn site "clinic"
        |> Frame.withSeries (Series.Create([| 2; 1 |], "id"))
    Assert.Equal("clinic", result[0].Name)
    Assert.Equal(180, result.Column<int>("minutes")[0])
    Assert.Equal(1, result.Column<int>("id")[1])
    Assert.Equal(2., input.Column(hours)[0])
    Assert.Equal("site", chosen[0].Name)
    Assert.Throws<ArgumentException>(fun () -> chosen |> Frame.renameColumnAt 0 "hours" |> ignore) |> ignore
    Assert.Throws<ArgumentException>(fun () -> chosen |> Frame.dropColumns [ site; hours ] |> ignore) |> ignore

[<Fact>]
let ``a selection also reorders weights and source positions`` () =
    let input = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "a"; "b"; "c"; "d"; "e" |], "id"))
    let positions = [| 4; 0; 4 |]
    let first = RowSelection.Create(5, positions)
    positions[0] <- 3
    let kept = first.Then(RowSelection.Create(3, [| 2; 1 |]))
    Assert.Equal<int>([| 4; 0 |], kept.Indices)
    Assert.Equal<float>([| 5.; 1. |], kept.Apply([| 1.; 2.; 3.; 4.; 5. |]))
    let ids = input |> Frame.takeRows kept |> Frame.columnNamed<string> "id"
    Assert.Equal<string>([| "e"; "a" |], ids)
    let mask = [| false; true; false; true; false |]
    let selected = input |> Frame.selectMask mask
    Assert.Equal<int>([| 1; 3 |], selected.Indices)
    Assert.Equal<string>([| "b"; "d" |], input |> Frame.filterMask mask |> Frame.columnNamed<string> "id")
    Assert.Throws<ArgumentException>(fun () -> input |> Frame.filterMask [||] |> ignore) |> ignore
    Assert.Throws<ArgumentOutOfRangeException>(fun () -> input |> Frame.takeIndices [| 1; -1 |] |> ignore) |> ignore

[<Fact>]
let ``an absent decimal differs from zero and unknown predicates have an explicit policy`` () =
    let fee = Col.Named<NaValue<decimal>>("fee")
    let present (v: decimal) = NaValue<decimal>.op_Implicit(v)
    let frame = DataFrame.Create(Series.Create([| present 0M; NaValue<decimal>.Na; present 12.50M |], "fee"))
    let kept = frame |> Frame.selectRows (fee.IsPresent())
    let known = frame |> Frame.takeRows kept |> Frame.column fee
    Assert.Equal(0M, known[0].Value)
    Assert.Equal(2uy, known[1].Value.Scale)
    let positive (v: NaValue<decimal>) = if v.IsNa then Nullable() else Nullable(v.Value > 0M)
    let rule = fee.MatchesNullable(positive, UnknownRowPolicy.Keep)
    let result = frame |> Frame.filterRows rule |> Frame.column fee
    Assert.True(result[0].IsNa)
    Assert.Equal(12.50M, result[1].Value)
    Assert.Throws<InvalidOperationException>(fun () -> frame.FilterRows(fee.MatchesNullable positive) |> ignore)
    |> ignore

[<Fact>]
let ``slices share values and copies retain the original labels and unused levels`` () =
    let levels = CategorySet<string>([| "low"; "medium"; "high" |], ordered = true)
    let source = Series.Create([| "low"; "medium" |], "stage", levels)
    source.ValueLabels.Add("low", "First")
    let input = DataFrame.Create(source)
    let slice = input |> Frame.sliceRows 0 1
    let copy = input |> Frame.takeIndices [| 0 |]
    let snapshot = input |> Frame.snapshot
    let empty = input |> Frame.filterRows (Col.Named<string>("stage").Matches(fun _ -> false))
    source[0] <- "medium"
    levels.Add("later") |> ignore
    source.ValueLabels.Add("medium", "Second")
    Assert.Equal("medium", slice.Column<string>("stage")[0])
    Assert.Equal("low", copy.Column<string>("stage")[0])
    Assert.Equal("low", snapshot.Column<string>("stage")[0])
    Assert.Empty(empty.Column<string>("stage"))
    for frame in [ copy; snapshot; empty ] do
        let series = Assert.IsType<ReadOnlySeries<string>>(frame[0])
        Assert.Equal<string>([| "low"; "medium"; "high" |], series.Categories)
        Assert.Equal("First", series.ValueLabels["low"])
        Assert.False(series.ValueLabels.ContainsValue("medium"))
