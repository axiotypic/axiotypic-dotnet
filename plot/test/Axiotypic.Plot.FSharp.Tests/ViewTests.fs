// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.ViewTests

open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Xunit

let private view = Plots.points [| 1.; nan; 3. |] [| 2.; 3.; 4. |] |> Figure.single |> Figure.prepare |> View.create

[<Fact>]
let ``A new view has no selection`` () = Assert.Equal(None, View.selection view)

[<Fact>]
let ``The last point has its own row after an omitted one`` () =
    match view |> View.apply ViewAction.SelectLast |> View.selection with
    | None -> Assert.Fail "Nothing is selected."
    | Some item ->
        Assert.Equal(System.Nullable 2, item.Row)
        Assert.Equal(4., item.Value<float> "y")

[<Fact>]
let ``Selecting None or Some changes only the selection`` () =
    let last = view |> View.apply ViewAction.SelectLast
    let cleared = last |> View.select None
    Assert.Equal(None, View.selection cleared)
    Assert.Equal(View.selection last, cleared |> View.select (View.selection last) |> View.selection)
    Assert.Same(view.Figure, cleared.VisibleFigure)

[<Fact>]
let ``A bin of a histogram has rows and no row of its own`` () =
    let selected =
        Mark.histogram (Bins.edges [| 0; 1; 4 |]) HistogramScale.Density [| 0; 1; 1; 2; 4 |]
        |> Panel.single
        |> Figure.single
        |> Figure.prepare
        |> View.create
        |> View.apply ViewAction.SelectLast
        |> View.selection

    match selected with
    | None -> Assert.Fail "Nothing is selected."
    | Some bin ->
        Assert.False bin.Row.HasValue
        Assert.Equal(System.Nullable 1, bin.Bin)
        Assert.Equal<int>([| 1; 2; 3; 4 |], bin.SourceRows)
