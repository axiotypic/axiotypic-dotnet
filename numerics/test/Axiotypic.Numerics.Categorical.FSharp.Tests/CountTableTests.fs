// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.Categorical.FSharp.Tests.CountTableTests

open System
open Axiotypic.Modeling.Tables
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
