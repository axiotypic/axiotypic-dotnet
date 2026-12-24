// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Calls the C# library from F#, with the examples of its README. The C# tests cover the results.
module Axiotypic.Forecasting.FSharp.Tests.ForecastingTests

open System
open Axiotypic.Forecasting
open Axiotypic.Numerics
open Xunit

let private income = Series.Create([| for month in 0..59 -> 1000.0 + 5.0 * float month + float (month * 7 % 12) |])

[<Fact>]
let ``a forecast gives a value for each month and a range for the total`` () =
    let method = Forecasters.LastSeason(season = 12)
    let forecast = method.Fit(income).Forecast(horizon = 12)
    let struct (low, high) = forecast.Total().GetInterval(level = 0.90)

    Assert.Equal(income[48], forecast.Periods[0].Point)
    Assert.True(low < forecast.Total().Point && forecast.Total().Point < high)

[<Fact>]
let ``a method can be fitted to a series, an array or a span`` () =
    let values = income.AsReadOnlySpan().ToArray()
    let total (model: ForecastModel) = model.Forecast(12).Total().Point
    let expected = Forecasters.LastValue().Fit income |> total

    Assert.Equal(expected, Forecasters.LastValue().Fit values |> total)
    Assert.Equal(expected, Forecasters.LastValue().Fit(ReadOnlySpan values) |> total)
