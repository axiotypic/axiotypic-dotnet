// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.CountTableTests

open System
open Axiotypic.Statistics.Modeling.Tables
open Axiotypic.DataFrames
open Xunit

[<Fact>]
let ``a dense table keeps mixed key types and rejects an excluded count`` () =
    let group = TableAxis.Create(name = "group", levels = [| "late"; "early" |])
    let score = TableAxis.Create("score", [| 3; 1 |])
    let axes = [| group; score |]
    let counts = [| 0L; 17L; 1L; 2L |]
    let table = CountTable.Create(axes, counts)

    Assert.Equal(20L, table.Total)
    Assert.Equal(3, table.GetIndex(1, 1))
    Assert.Equal(17L, table.Counts[1])
    Assert.Equal(1, score.Levels<int>().IndexOf(1))

    let support = CellMask.Create([| true; false; true; true |])

    Assert.Throws<ArgumentException>(fun () -> CountTable.Create(axes, counts, support = support) |> ignore) |> ignore

[<Fact>]
let ``empty fixed profiles keep their positions but supply no active cells`` () =
    let group = TableAxis.Create("group", [| "a"; "b" |])
    let result = TableAxis.Create("result", [| 0; 1 |])
    let table = CountTable.Create([| group; result |], [| 0L; 0L; 3L; 0L |])
    let sample = SamplingPlan.FixedBy(group).Apply(table)

    Assert.True(sample.IsEmptyStratum(0))
    Assert.Equal<int>([| 2; 3 |], sample.ActiveCells.ToArray())
    Assert.Equal<int64>([| 0L; 3L |], sample.FixedTotals.ToArray())
    Assert.Throws<ArgumentException>(fun () -> SamplingPlan.FixedBy(group, group) |> ignore) |> ignore

[<Fact>]
let ``frame rows add only for observations and survive reordering`` () =
    let a = TableAxis.Create("a", [| 1; 2 |])
    let b = TableAxis.Create("b", [| 3; 4 |])
    let axes = [| a; b |]

    let frame =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create<int>([| 2; 1; 2 |], "a"),
            ReadOnlySeries.Create<int>([| 3; 4; 3 |], "b"),
            ReadOnlySeries.Create<int64>([| 5L; 6L; 7L |], "n")
        )

    let counts = CountTable.FromFrame(frame, axes)
    let moved = counts.Reorder(b, a)
    Assert.Equal<int64>([| 2L; 1L |], moved.Margin(b))
    Assert.Equal<int>([| 1; 0; 1 |], moved.Project(a).SourceRowMap.ToArray())

    Assert.Throws<ArgumentException>(fun () -> CountTable.FromCells(frame, axes, countColumn = "n") |> ignore) |> ignore

    let grouped =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create<int>([| 2; 1 |], "a"),
            ReadOnlySeries.Create<int>([| 3; 4 |], "b"),
            ReadOnlySeries.Create<int64>([| 12L; 6L |], "n")
        )

    let cells = CountTable.FromCells(grouped, axes, countColumn = "n")
    Assert.Equal<int64>([| 0L; 6L; 12L; 0L |], cells.Counts.ToArray())
    Assert.Equal<int>([| 1; 2 |], cells.Reorder(b, a).SourceRowMap.ToArray())
