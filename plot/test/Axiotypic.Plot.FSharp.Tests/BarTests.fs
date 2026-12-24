// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.BarTests

open System
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Xunit

let private stages =
    Series.Create([| 70; 40; 70 |], "stage", CategorySet.CreateOrdered(ReadOnlySpan<int>([| 40; 10; 70 |])))

[<Fact>]
let ``The stage chart counts one, zero and two in declared order`` () =
    let table = (Plot.counts stages |> Figure.single |> Figure.prepare).Table "layer-1"

    Assert.Equal<int>([| 40; 10; 70 |], table.Values<int> "key")
    Assert.Equal<int>([| 1; 0; 2 |], table.Values<int> "count")

[<Fact>]
let ``The histogram of the example has densities of one fifth and four fifteenths`` () =
    let bars =
        [| 0.; 1.; 1.; 2.; 4. |]
        |> Mark.histogram (Bins.edges [| 0.; 1.; 4. |]) HistogramScale.Density
        |> Mark.withKey "heights"

    let table = (bars |> Panel.single |> Figure.single |> Figure.prepare).Table "heights"

    Assert.Equal<int>([| 1; 4 |], table.Values<int> "count")
    Assert.Equal<float>([| 1. / 5.; 4. / 15. |], table.Values<float> "density")
    Assert.Equal(Nullable 0, table.CountBelow)

[<Fact>]
let ``Every function gives the same layer as the C# method`` () =
    let one, two = Column.ofArray [| 1 |], Column.ofArray [| 2 |]
    let bins = Bins.edges [| 0m; 1m |]

    Assert.Equal(Mark.Bars(one, two), Mark.barsColumns one two)
    Assert.Equal(Mark.Counts one, Mark.countsColumn one)
    Assert.Equal(Mark.Histogram(one, bins, HistogramScale.Count), Mark.histogramColumn bins HistogramScale.Count one)
    Assert.Equal(Mark.Histogram(one, bins, HistogramScale.Count), Mark.histogram bins HistogramScale.Count [| 1 |])

    // Each argument differs, so that no two can trade places.
    let three, four = Column.ofArray [| 3. |], Column.ofArray [| 4. |]
    Assert.Equal(Mark.Rectangles(one, two, three, four), Mark.rectangles one two three four)
    Assert.Equal(Mark.RuleX 1.5, Mark.ruleX 1.5)
    Assert.Equal(Mark.RuleY 1.5, Mark.ruleY 1.5)
    Assert.Equal(Axis.Category(), Axis.category)
    Assert.Equal(Plot.Bars([| "a" |], [| 1 |]), Plot.bars [| "a" |] [| 1 |])
    Assert.Equal(Plot.Bars(one, two), Plot.barsColumns one two)
