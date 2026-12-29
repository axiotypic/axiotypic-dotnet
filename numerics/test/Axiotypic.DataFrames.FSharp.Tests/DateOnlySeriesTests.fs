// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.DateOnlySeriesTests

open System
open System.Text.Json
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Serialization
open Xunit

[<Fact>]
let ``the typed readers distinguish the first day from NA`` () =
    let bytes = Text.Encoding.UTF8.GetBytes("""["0001-01-01",null]""")
    let mutable reader = Utf8JsonReader(ReadOnlySpan bytes)
    Assert.True(reader.Read())
    let days = SeriesValuesJsonReader.ReadNaDateOnlyValues(&reader, 2)
    Assert.Equal(DateOnly.MinValue, days[0].Value)
    Assert.True(days[1].IsNa)
    Assert.Equal(SeriesDataType.NaDateOnly, days.DataType)
    Assert.Equal(SeriesDataTypeLabel.NaDateOnly, Series.GetDataTypeLabel(days.DataType))

[<Fact>]
let ``resampling a plain date column returns plain dates`` () =
    let bytes = Text.Encoding.UTF8.GetBytes("""["2024-02-01","2024-02-29"]""")
    let mutable reader = Utf8JsonReader(ReadOnlySpan bytes)
    Assert.True(reader.Read())
    let days = SeriesValuesJsonReader.ReadDateOnlyValues(&reader, 2)
    Assert.Equal(SeriesDataType.DateOnly, days.DataType)
    let hours = [| 2.; 3. |]
    let frame = DataFrame.Create(days.WithName("day"), Series.Create(hours, "hours")).AsReadOnly()
    let months = frame.Resample<float>("day", "hours", ResamplingFrequency.Monthly, ResamplingMethod.Sum)
    let direct =
        Resampler.Resample<float>(
            days.AsReadOnlySpan(),
            ReadOnlySpan hours,
            ResamplingFrequency.Monthly,
            ResamplingMethod.Sum
        )
    for result in [ months; direct ] do
        Assert.Equal<DateOnly>([| DateOnly(2024, 2, 1) |], result.Column<DateOnly>("period"))
        Assert.Equal<float>([| 5. |], result.Column<float>("value"))
