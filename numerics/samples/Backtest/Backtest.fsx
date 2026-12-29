#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildForecasting.fsx"
#load "../ForecastingReferences.fsx"
#load "../Income.fs"

open System
open Axiotypic.Statistics.Forecasting
open Axiotypic.Statistics

type StraightLine() =
    inherit Forecaster("Straight line")

    override _.FitCore history =
        let length = history.Length
        let months = Array.init length float
        let line = LinearRegression.Fit<float, float>(ReadOnlySpan months, history)

        { new ForecastModel() with
            member _.ForecastCore horizon =
                let points = Array.init horizon (fun i -> line.Intercept + line.Slope * float (length + i))
                Forecast(Array.map ForecastValue.FromPoint points, ForecastValue.FromPoint(Array.sum points))
        }

// At each starting point, fit the line to the past and predict the next 12 months.
let report = Backtest.Run(StraightLine(), Income.monthly, horizon = 12, origins = 24, season = 12)
printfn "%O" report
