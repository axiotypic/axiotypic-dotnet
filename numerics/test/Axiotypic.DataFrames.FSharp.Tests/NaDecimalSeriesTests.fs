// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.NaDecimalSeriesTests

open System
open System.IO
open System.Text.Json
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Serialization
open Xunit

let private present (value: decimal) = NaValue<decimal>.op_Implicit(value)

let private readCell (json: string) (settings: JsonSerializerOptions) =
    JsonSerializer.Deserialize(json, typeof<SeriesValue>, settings) |> Assert.IsType<SeriesValue>

let private options generated =
    if generated then DataFrameJsonSharedOptions.SourceGenerated else DataFrameJsonSharedOptions.Reflected

[<Fact>]
let ``the array reader keeps the scale of an exact decimal`` () =
    let bytes = Text.Encoding.UTF8.GetBytes("[null,1250e-2]")
    let mutable reader = Utf8JsonReader(ReadOnlySpan bytes)
    Assert.True(reader.Read())
    let values = SeriesValuesJsonReader.ReadNaDecimalValues(&reader, 2)
    Assert.True(values[0].IsNa)
    Assert.Equal(12.50M, values[1].Value)
    Assert.Equal(2uy, values[1].Value.Scale)

[<Fact>]
let ``decimal cells keep zero separate from missing in both kinds of frame`` () =
    let data = [| present 0M; Unchecked.defaultof<NaValue<decimal>>; present 12.50M |]
    let frame = DataFrame.Create(Series.Create(data, "fee"))
    let view = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(data, "fee"))
    Assert.Equal(0M, (frame.Rows[0][0]).ToNaDecimal().Value)
    Assert.True((view.Rows[1][0]).ToNaDecimal().IsNa)
    Assert.Equal(SeriesValue.FromNaDecimal(present 12.50M), frame.Rows[2][0])
    Assert.Equal(2uy, (view.Rows[2][0]).ToNaDecimal().Value.Scale)
    Assert.Throws<InvalidOperationException>(fun () -> (frame.Rows[0][0]).ToDecimal() |> ignore) |> ignore

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``both JSON readers and writers agree with the C# fixture`` generated =
    let settings = options generated
    let path = Path.Combine(AppContext.BaseDirectory, "Serialization", "Fixtures", "na-decimal.json")
    let json = File.ReadAllText(path).TrimEnd()
    let amounts = [| present 0M; NaValue<decimal>.Na; present 12.50M; present 1.0000000000000001M |]
    let column = ReadOnlySeries.Create(amounts)
    Assert.Equal(json, JsonSerializer.Serialize(column, settings))
    Assert.Equal(json, JsonSerializer.Serialize<Series>(Series.Create(amounts), settings))

    let check (series: IReadOnlySeries<NaValue<decimal>>) =
        Assert.Equal<NaValue<decimal>>(amounts, series)
        Assert.True(series[1].IsNa)
        Assert.Equal(2uy, series[2].Value.Scale)

    check (JsonSerializer.Deserialize<Series<NaValue<decimal>>>(json, settings) |> nonNull)
    check (JsonSerializer.Deserialize<ReadOnlySeries<NaValue<decimal>>>(json, settings) |> nonNull)
    check (Assert.IsType<Series<NaValue<decimal>>>(JsonSerializer.Deserialize<Series>(json, settings)))
    check (Assert.IsType<ReadOnlySeries<NaValue<decimal>>>(JsonSerializer.Deserialize<ReadOnlySeries>(json, settings)))

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``frames and tagged cells round trip both decimal limits and NA`` generated =
    let settings = options generated
    let data = [| present Decimal.MinValue; NaValue<decimal>.Na; present Decimal.MaxValue; present 12.50M |]
    let column = Series.Create(data, "fee")
    column.ValueLabels.Add(present 12.5M, "standard")
    let frame = DataFrame.Create(column)
    let json = JsonSerializer.Serialize(frame, settings)
    let copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, settings) |> nonNull
    let restored = JsonSerializer.Deserialize<DataFrame>(JsonSerializer.Serialize(copy, settings), settings) |> nonNull
    let fees = Assert.IsType<Series<NaValue<decimal>>>(restored[0])
    Assert.Equal("standard", fees.ValueLabels[present 12.50M])
    Assert.Equal(2uy, fees[3].Value.Scale)

    for i in 0 .. data.Length - 1 do
        let cell = JsonSerializer.Serialize(copy.Rows[i][0], settings)
        let value = readCell cell settings
        Assert.Equal<NaValue<decimal>>(data[i], value.ToNaDecimal())
        Assert.Equal<NaValue<decimal>>(data[i], fees[i])

        if data[i].HasValue then Assert.Equal(data[i].Value.Scale, value.ToNaDecimal().Value.Scale)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``a tagged decimal cannot silently underflow to zero`` generated =
    let json = """{"d":"na_decimal","v":1e-29}"""
    Assert.Throws<JsonException>(fun () -> readCell json (options generated) |> ignore) |> ignore
