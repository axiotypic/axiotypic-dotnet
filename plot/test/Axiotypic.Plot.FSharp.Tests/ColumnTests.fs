// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.ColumnTests

open System
open System.Collections.Immutable
open System.Runtime.InteropServices
open Axiotypic.DataFrames
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Xunit

[<Fact>]
let ``Changing the array afterwards has no effect`` () =
    let values = [| 1.0; nan; 3.0; 4.0 |]
    let whole = Column.ofArray values
    let slice = Column.ofArray values[2..3]
    Array.fill values 0 4 0.0

    Assert.Equal<float>([| 1.0; nan; 3.0; 4.0 |], whole.Values)
    Assert.Equal<float>([| 3.0; 4.0 |], slice.Values)
    Assert.Equal<bool list>([ true; false; true; true ], [ for row in 0..3 -> whole.IsValid row ])

[<Fact>]
let ``Only an immutable array is shared`` () =
    let values = [| "a"; "b" |]
    let shared = Column.ofImmutableArray (ImmutableCollectionsMarshal.AsImmutableArray values)
    let copied = Column.ofArray values

    Assert.Same(values, ImmutableCollectionsMarshal.AsArray shared.Values)
    Assert.NotSame(values, ImmutableCollectionsMarshal.AsArray copied.Values)

[<Fact>]
let ``The C# factories work beside the F# module`` () =
    let days = Column.Copy [| DateOnly(2026, 12, 23); DateOnly(2026, 12, 24) |]
    let prices = Column.FromSeries(Series<decimal>([| 1.5m; 2.5m |]))

    Assert.Equal(DateOnly(2026, 12, 24), days.Values[1])
    Assert.Equal(2.5m, prices.Values[1])

type private Stage =
    | Started
    | Processing
    | Completed

[<Fact>]
let ``Categories given in order agree with a series`` () =
    let stages = [| "Started"; "Processing"; "Completed" |]
    let values = [| "Completed"; "Started" |]
    let set = CategorySet.CreateOrdered(ReadOnlySpan<string> stages)
    let series = Column.FromSeries(Series<string>(values).WithCategories set)
    let column = values |> Column.ofCategorical stages
    let direct = Column.Categorical(values, stages)
    values[0] <- "Processing"
    Array.Reverse stages

    Assert.Equal(series, column)
    Assert.Equal(series, direct)

    let table =
        (column |> Plots.countsColumn MissingObservationHandling.Reject |> Figure.single |> Figure.prepare).GetTable
            "layer-1"
    Assert.Equal<string>([ "Started"; "Processing"; "Completed" ], table.Values<string> "category")
    Assert.Equal<int>([ 1; 0; 1 ], table.Values<int> "count")

[<Fact>]
let ``The cases of a union can be categories`` () =
    let column = [| Completed; Started; Completed |] |> Column.ofCategorical [| Started; Processing; Completed |]
    let table =
        (column |> Plots.countsColumn MissingObservationHandling.Reject |> Figure.single |> Figure.prepare).GetTable
            "layer-1"
    Assert.Equal<int>([ 1; 0; 2 ], table.Values<int> "count")

[<Fact>]
let ``A null in an array of text has no category`` () =
    // The module function cannot take this array, because 'T | null excludes a value type such as int.
    let values: (string | null) array = [| "a"; null |]
    let column = Column.Categorical(values, [| "a"; "b" |])
    let table =
        (column |> Plots.countsColumn MissingObservationHandling.Omit |> Figure.single |> Figure.prepare).GetTable
            "layer-1"

    Assert.Equal<int>([ 1; 0 ], table.Values<int> "count")
    Assert.Equal<int>([ 1 ], table.OmittedRows)
    Assert.Equal<int>([| 2; 1 |], (Column.ofCategorical [| 1; 2 |] [| 2; 1 |]).Values)

[<Fact>]
let ``Categories and values are checked under their own names`` () =
    let check name (create: unit -> Column<string>) =
        Assert.Throws<ArgumentException>(name, (fun () -> create () |> ignore)) |> ignore

    check "categories" (fun () -> Column.ofCategorical [| "a"; "a" |] [| "a" |])
    check "values" (fun () -> Column.ofCategorical [| "a" |] [| "b" |])

[<Fact>]
let ``A missing array is rejected`` () =
    Assert.Throws<ArgumentNullException>("values", (fun () -> Column.ofArray Unchecked.defaultof<int array> |> ignore))
    |> ignore

    Assert.Throws<ArgumentException>(
        "values",
        (fun () -> Column.ofImmutableArray Unchecked.defaultof<ImmutableArray<int>> |> ignore)
    )
    |> ignore
