// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.SampleShapeTests

open System
open System.Globalization
open System.Linq
open Axiotypic.Drawing
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics
open Axiotypic.Plot
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open Xunit

let private sample = [| 3.0; 1.0; 2.0; 3.0; 3.0 |]

[<Fact>]
let ``each statistic of a sample can be called without type arguments`` () =
    let distribution = EmpiricalDistribution.Create(ReadOnlySpan sample)
    Assert.Equal<float>([| 1.0; 2.0; 3.0 |], distribution.Points.ToArray())
    Assert.Equal<float>([| 0.2; 0.4; 1.0 |], distribution.Probabilities.ToArray())

    let weighted = EmpiricalDistribution.Create(ReadOnlySpan [| 5; 1; 5 |], ReadOnlySpan [| 1.0; 2.0; 1.0 |])

    Assert.Equal(0.5, weighted.CumulativeProbability 4.0)
    Assert.Equal(0.0, SampleShape.MedianAbsoluteDeviation(ReadOnlySpan sample))
    Assert.Equal(
        1.4826022185056018,
        SampleShape.MedianAbsoluteDeviation(ReadOnlySpan [| 1; 2; 3 |], matchNormal = true)
    )
    Assert.Equal(1.0, SampleShape.InterquartileRange(ReadOnlySpan sample))
    Assert.Equal(2.0, SampleShape.InterquartileRange(Series.Wrap [| 1; 2; 3 |], QuantileMethod.Weibull))
    Assert.Equal<float>([| 1.5; 2.5 |], SampleShape.QuantileDots(ReadOnlySpan [| 1; 2; 3 |], 2))
    Assert.Equal<float>([| 0.5; 1.5; 2.5; 3.5 |], SampleShape.BinEdges(ReadOnlySpan sample))

/// Draws a histogram with automatic bins, and returns the count in each.
let private drawnCounts (values: 'T array) (edges: float array) =
    let layer = Mark.Histogram(values, Bins.Edges(ReadOnlySpan edges), HistogramScale.Count)
    let figure = Figure.Single(Panel.Create(ReadOnlySpan [| layer |])).Prepare()
    let table = figure.GetTable "layer-1"
    Assert.Empty table.UnderflowRows
    Assert.Empty table.OverflowRows

    let layout = figure.Layout(SizeD(640.0, 480.0), TextStyle(DejaVuSans.Regular, 12.0), CultureInfo.InvariantCulture)

    Assert.Empty layout.Diagnostics
    table.Values<int>("count").ToArray()

[<Fact>]
let ``Plot draws every value in the automatic bins`` () =
    let counts = [| 5; 2; 3; 3 |]
    Assert.Equal<int>([| 1; 2; 0; 1 |], drawnCounts counts (SampleShape.BinEdges(ReadOnlySpan counts)))

    let measured = [| 0.0; 1.5; 3.5; 6.0 |]
    Assert.Equal<int>([| 2; 1; 1 |], drawnCounts measured (SampleShape.BinEdges(ReadOnlySpan measured)))

    let single = [| 0.25 |]
    Assert.Equal<int>([| 1 |], drawnCounts single (SampleShape.BinEdges(ReadOnlySpan single)))

    // Plot compares exact values, and a double cannot hold these.
    let precise = [| 0.1m; 0.2m; 0.3000000000000000000000000001m |]
    Assert.Equal(3, Array.sum (drawnCounts precise (SampleShape.BinEdges(ReadOnlySpan precise))))
