// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.NumericBinsTests

open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

let private age = Col.Named<NaInt<int>>("age")
let private band = Col.Named<NaValue<string>>("age_band")

let private frame (ages: NaInt<int> array) = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(ages, "age"))

let private names (frame: ReadOnlyDataFrame) =
    [ for value in frame.Column(band) -> if value.HasValue then Some value.Value else None ]

[<Fact>]
let ``ages fall in the band that starts at or below them`` () =
    let ages = frame [| NaInt<int> 14; NaInt<int> 15; NaInt<int> 24; NaInt<int> 25; NaInt<int>.Na |]
    let closed = NumericBins.FromWholeNumbers([| 15; 25; 35 |], ClosedSide.Left)
    let error =
        Assert.Throws<InvalidOperationException>(fun () -> ages |> Frame.withColumn (age.Bin(band, closed)) |> ignore)
    Assert.Contains("Row 0 of column 'age' holds 14", error.Message)

    let bins = NumericBins.FromWholeNumbers([ 15; 25; 35 ], ClosedSide.Left, openEnds = true)
    let result = ages |> Frame.withColumn (age.Bin(band, bins))
    Assert.Equal<string option list>([ Some "below 15"; Some "15–24"; Some "15–24"; Some "25–34"; None ], names result)

    let later = frame [| NaInt<int> 25; NaInt<int> 14 |] |> Frame.withColumn (age.Bin(band, bins))
    Assert.Equal<string option list>([ Some "25–34"; Some "below 15" ], names later)

[<Fact>]
let ``bins take names and a quantile method from F#`` () =
    let minutes = Col.Named<float>("minutes")
    let speed = Col.Named<NaValue<string>>("speed")
    let calls = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 1.; 2.; 3.; 4.; nan |], "minutes"))
    let bins =
        calls |> Frame.column minutes |> fun times -> times.CreateQuantileBins(2, method = QuantileMethod.InvertedCdf)
    Assert.Equal<float>([ 2. ], bins.Edges)

    let result = calls |> Frame.withColumn (minutes.Bin(speed, bins.WithNames("short", "long")))
    let speeds = result.Column(speed)
    Assert.Equal<string>([ "short"; "short"; "long"; "long" ], [ for i in 0..3 -> speeds[i].Value ])
    Assert.True(speeds[4].IsNa)
