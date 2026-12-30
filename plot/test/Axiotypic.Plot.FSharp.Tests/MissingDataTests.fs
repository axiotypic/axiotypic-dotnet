// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.MissingDataTests

open System
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Xunit

let private runs (y: Column<'T>) =
    // A line joins the rows of one run and has a gap before the next.
    let figure = Mark.lineColumns (Column.ofArray [| 0; 1; 2; 3 |]) y |> Panel.single |> Figure.single
    let layer = (Figure.prepare figure).Panels[0].Layers[0]
    [ for run in layer.Runs -> run.Start, run.Length ]

[<Fact>]
let ``Every kind of missing value breaks the line at the same row`` () =
    // Row 2 is missing, so rows 0 and 1 are joined and row 3 is alone.
    let expected = [ 0, 2; 3, 1 ]

    Assert.Equal<(int * int) list>(expected, Column.ofOptions [| Some 1; Some 2; None; Some 4 |] |> runs)

    Assert.Equal<(int * int) list>(
        expected,
        Column.ofValueOptions [| ValueSome 1m; ValueSome 2m; ValueNone; ValueSome 4m |] |> runs
    )

    Assert.Equal<(int * int) list>(expected, Column.ofMasked [| true; true; false; true |] [| 1; 2; 900; 4 |] |> runs)
    Assert.Equal<(int * int) list>(expected, Column.ofArray [| 1.; 2.; nan; 4. |] |> runs)
    Assert.Equal<(int * int) list>(expected, Column.ofOptions [| Some 1.; Some 2.; Some nan; Some 4. |] |> runs)

    Assert.Equal<(int * int) list>(
        expected,
        Column.FromNullable [| Nullable 1.; Nullable 2.; Nullable(); Nullable 4. |] |> runs
    )

    Assert.Equal<(int * int) list>(
        expected,
        Column.ofArray [| NaInt<int>(1); NaInt<int>(2); NaInt<int>.Na; NaInt<int>(4) |] |> runs
    )

[<Fact>]
let ``Every kind of missing value gives equal columns`` () =
    let expected = Column.ofArray [| 1.; nan; 3. |]

    Assert.Equal(expected, Column.ofOptions [| Some 1.; None; Some 3. |])
    Assert.Equal(expected, Column.ofValueOptions [| ValueSome 1.; ValueNone; ValueSome 3. |])
    Assert.Equal(expected, Column.ofMasked [| true; false; true |] [| 1.; 2.; 3. |])

[<Fact>]
let ``Option columns copy values and preserve missing rows with or without a mask`` () =
    for values in [ [||]; [| Some 0.; Some nan |]; [| Some 0.; None; Some nan; None |] ] do
        let valueOptions = Array.map ValueOption.ofOption values
        let expected = Column.ofArray (Array.map (Option.defaultValue nan) values)
        let first = Column.ofOptions values
        let second = Column.ofValueOptions valueOptions
        Array.fill values 0 values.Length (Some 1.)
        Array.fill valueOptions 0 valueOptions.Length (ValueSome 1.)

        Assert.Equal(expected, first)
        Assert.Equal(expected, second)

[<Fact>]
let ``Options can hold text`` () =
    let column = Column.ofOptions [| Some "low"; None |]

    Assert.Equal<bool list>([ true; false ], [ column.IsValid 0; column.IsValid 1 ])

[<Fact>]
let ``A missing array or flag is rejected`` () =
    Assert.Throws<ArgumentException>("present", (fun () -> Column.ofMasked [| true |] [| 1; 2 |] |> ignore)) |> ignore

    Assert.Throws<ArgumentNullException>(
        "values",
        (fun () -> Column.ofOptions Unchecked.defaultof<int option array> |> ignore)
    )
    |> ignore

    Assert.Throws<ArgumentNullException>(
        "values",
        (fun () -> Column.ofValueOptions Unchecked.defaultof<int voption array> |> ignore)
    )
    |> ignore

[<Fact>]
let ``A figure with only missing values is empty`` () =
    let figure = Column.ofOptions [| None; None; None; None |]: Column<float>
    let prepared = Plots.pointsColumns figure figure |> Figure.single |> Figure.prepare

    Assert.True prepared.IsEmpty
    Assert.False (Plots.points [| 1 |] [| 1 |] |> Figure.single |> Figure.prepare).IsEmpty
