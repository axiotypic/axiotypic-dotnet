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

[<Fact>]
let ``A missing array is rejected`` () =
    Assert.Throws<ArgumentNullException>("values", (fun () -> Column.ofArray Unchecked.defaultof<int array> |> ignore))
    |> ignore

    Assert.Throws<ArgumentException>(
        "values",
        (fun () -> Column.ofImmutableArray Unchecked.defaultof<ImmutableArray<int>> |> ignore)
    )
    |> ignore
