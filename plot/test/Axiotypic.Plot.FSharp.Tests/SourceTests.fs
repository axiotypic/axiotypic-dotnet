// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.SourceTests

open System
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Xunit

let private named (name: string) (values: 'T array) = ReadOnlySeries<'T>(values, name = name) :> ReadOnlySeries

let private frame =
    ReadOnlyDataFrame.Create(ReadOnlySpan [| named "dose" [| 0.; 1.; 10. |]; named "response" [| 10.; -7.; 22. |] |])

[<Fact>]
let ``The frame example draws the same figure as C#`` () =
    let source = Source.ofFrame frame
    let dose = Source.column<float> "dose" source
    let response = Source.column<float> "response" source
    let figure = Plots.pointsColumns dose response |> Figure.single

    let fromCSharp =
        let source = Source.FromFrame frame
        Figure.Single(Plots.Points(source.Column<float> "dose", source.Column<float> "response"))

    Assert.Equal(fromCSharp, figure)
    Assert.Equal<float>([ 0.; 1.; 10. ], dose.Values)
    let prepared = Figure.prepare figure
    Assert.Equal("dose", prepared.Panels[0].X.Title)
    Assert.Equal("response", prepared.Panels[0].Y.Title)

[<Fact>]
let ``A wrong name or type fails when the column is bound`` () =
    let source = Source.ofFrame frame

    Assert.Throws<ArgumentException>("name", (fun () -> Source.column<float> "Dose" source |> ignore)) |> ignore

    Assert.Throws<ArgumentException>("name", (fun () -> Source.column<decimal> "dose" source |> ignore)) |> ignore

    Assert.Throws<ArgumentOutOfRangeException>("index", (fun () -> Source.columnAt<float> 2 source |> ignore)) |> ignore

    Assert.Same(Source.column<float> "response" source, Source.columnAt<float> 1 source)

[<Fact>]
let ``The C# methods take a name or a position from F#`` () =
    let source = Source.FromFrame frame

    Assert.Equal<float>([ 10.; -7.; 22. ], source.Column<float>("response").Values)
    Assert.Same(source.Column<float>("response"), source.Column<float>(1))

    Assert.Throws<ArgumentOutOfRangeException>("index", (fun () -> source.Column<float>(-1) |> ignore)) |> ignore

[<Fact>]
let ``A strided tensor gives the values that it shows`` () =
    let view = ReadOnlyTensorSpan<float>([| 1.; 2.; 3.; 4.; 5. |], ReadOnlySpan [| 3n |], ReadOnlySpan [| 2n |])

    Assert.Equal(Column.ofArray [| 1.; 3.; 5. |], Column.ofTensor &view)
