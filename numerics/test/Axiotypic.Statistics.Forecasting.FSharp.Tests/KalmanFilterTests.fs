// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Calls the filter from F#, with the example of the library's README. The C# tests cover the calculation.
module Axiotypic.Statistics.Forecasting.FSharp.Tests.KalmanFilterTests

open System
open Axiotypic.Numerics.Conditioning
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Statistics.Forecasting.StateSpace
open Xunit

let private start =
    let covariance = NumericMatrix([| [| 1.0; 0.0 |]; [| 0.0; 1.0 |] |]).AsReadOnlyTensorSpan()
    FilterState.Create(ReadOnlySpan [| 0.0; 1.0 |], &covariance)

let private move =
    let matrix = NumericMatrix([| [| 1.0; 1.0 |]; [| 0.0; 1.0 |] |]).AsReadOnlyTensorSpan()
    let changes = NumericMatrix([| [| 0.0; 0.0 |]; [| 0.0; 0.5 |] |]).AsReadOnlyTensorSpan()
    StateTransition(&matrix, ReadOnlySpan [| 0.0; 0.0 |], &changes)

let private sensor =
    let design = NumericMatrix([| [| 1.0; 0.0 |] |]).AsReadOnlyTensorSpan()
    let error = NumericMatrix([| [| 1.0 |] |]).AsReadOnlyTensorSpan()
    StateMeasurement(&design, ReadOnlySpan [| 0.0 |], &error)

let private readings = [| 0.5; 1.0; Double.NaN; 4.0 |]
let private periods = [| for reading in readings -> FilterPeriod(move, sensor, ReadOnlySpan [| reading |]) |]

[<Fact>]
let ``a filter gives the last result or the whole history`` () =
    let last = KalmanFilter.Run(start, StartingTime.FirstPeriod, periods)
    let history = KalmanFilter.RunWithHistory(start, StartingTime.FirstPeriod, periods)

    Assert.True last.Succeeded
    Assert.Equal(3.86, Math.Round(last.Mean[0], 2))
    Assert.Equal(1.32, Math.Round(last.Mean[1], 2))
    Assert.Equal(0.91, Math.Round(last.Covariance[ReadOnlySpan [| 1n; 1n |]], 2))
    Assert.Equal(4, history.Count)
    Assert.Equal(last.LogLikelihood, history[3].LogLikelihood)
    Assert.Equal(last.LogLikelihood, history |> Seq.sumBy _.LogDensity, 1e-12)
    Assert.True(Double.IsNaN history[2].Residual[0])
    Assert.Equal(0.0, history[2].LogDensity)

[<Fact>]
let ``separate steps can be folded over the readings`` () =
    let observe (state: FilterState) reading : FilterState = state.Observe(sensor, ReadOnlySpan [| reading |])
    let step (state: FilterState) reading = observe (state.Predict move) reading
    let states = readings |> Array.skip 1 |> Array.scan step (observe start readings[0])
    let history = KalmanFilter.RunWithHistory(start, StartingTime.FirstPeriod, periods)

    Assert.Equal<float list>([ for state in states -> state.Mean[1] ], [ for update in history -> update.Mean[1] ])

    let mutable state = start
    for reading in readings do
        state <- state.Predict(move).Observe(sensor, ReadOnlySpan [| reading |])

    let last = KalmanFilter.Run(start, StartingTime.PeriodBefore, periods)
    Assert.Equal(last.Mean[0], state.Mean[0])

[<Fact>]
let ``one missing reading of a correlated pair leaves a scalar update`` () =
    let variance = NumericMatrix([| [| 1.0 |] |]).AsReadOnlyTensorSpan()
    let design = NumericMatrix([| [| 1.0 |]; [| 1.0 |] |]).AsReadOnlyTensorSpan()
    let error = NumericMatrix([| [| 4.0; 1.0 |]; [| 1.0; 3.0 |] |]).AsReadOnlyTensorSpan()
    let pair = StateMeasurement(&design, ReadOnlySpan [| 1.0; -1.0 |], &error)
    let state = FilterState.Create(ReadOnlySpan [| 1.0 |], &variance)

    let both = state.Observe(pair, ReadOnlySpan [| 3.0; -1.0 |])
    Assert.Equal(15.0 / 16.0, both.Mean[0], 1e-12)
    Assert.Equal(11.0 / 16.0, both.Covariance[ReadOnlySpan [| 0n; 0n |]], 1e-12)
    Assert.Equal(-3.630421427529236, both.LogDensity, 1e-12)

    let first = state.Observe(pair, ReadOnlySpan [| 3.0; Double.NaN |])
    Assert.Equal(1.2, first.Mean[0], 1e-12)
    Assert.Equal(0.8, first.Covariance[ReadOnlySpan [| 0n; 0n |]], 1e-12)

[<Fact>]
let ``a period can have no transition or no measurement`` () =
    let last = KalmanFilter.Run(start, StartingTime.FirstPeriod, [| FilterPeriod(null); FilterPeriod(move) |])

    Assert.Equal<float>([| 1.0; 1.0 |], last.Mean.ToArray())
    Assert.Equal(0.0, last.LogLikelihood)

[<Fact>]
let ``a failed step says why`` () =
    let exact =
        let design = NumericMatrix([| [| 1.0; 0.0 |] |]).AsReadOnlyTensorSpan()
        let none = NumericMatrix([| [| 0.0 |] |]).AsReadOnlyTensorSpan()
        StateMeasurement(&design, ReadOnlySpan [| 0.0 |], &none)

    let failed = start.Observe(exact, ReadOnlySpan [| 1.0 |]).Observe(exact, ReadOnlySpan [| 1.0 |])
    Assert.Equal(GaussianConditioningStatus.SingularInnovation, failed.Status)
    Assert.Throws<InvalidOperationException>(fun () -> failed.LogLikelihood |> ignore) |> ignore
