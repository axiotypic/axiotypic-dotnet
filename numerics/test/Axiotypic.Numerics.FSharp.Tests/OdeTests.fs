// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.OdeTests

open System
open Axiotypic.Numerics.DifferentialEquations
open Xunit

[<Fact>]
let ``evaluate an adaptive scalar solution at several times`` () =
    let decay = Func<float, float, float>(fun _ y -> -0.5 * y)
    let options = OdeOptions(RelativeTolerance = 1e-10, AbsoluteTolerance = 1e-12)
    let result = Ode.Solve(decay, 0.0, 1.0, 10.0, options)
    Assert.Equal(OdeStatus.Converged, result.Status)
    Assert.Equal(exp -2.5, result.Evaluate(5.0), 1e-10)
    let values = Array.zeroCreate<float> 3
    result.Evaluate(ReadOnlySpan<float>([| 10.0; 0.0; 3.0 |]), Span<float>(values))
    Assert.Equal(result.FinalValue, values[0])
    Assert.Equal(1.0, values[1])
    Assert.Equal(exp -1.5, values[2], 1e-10)

[<Fact>]
let ``a system can stop at the first downward crossing`` () =
    let rates =
        OdeFunction(fun _ y dy ->
            dy[0] <- y[1]
            dy[1] <- -y[0])
    let zero = OdeEvent(OdeEventFunction(fun _ y -> y[0]), OdeEventDirection.Falling, true)
    let options = OdeOptions(Method = OdeMethod.RK4, InitialStep = 0.01, Events = [| zero |])
    let result = Ode.Solve(rates, 0.0, ReadOnlySpan<float>([| 1.0; 0.0 |]), 5.0, options)
    Assert.Equal(OdeStatus.TerminalEvent, result.Status)
    Assert.Equal(Math.PI / 2.0, result.FinalTime, 1e-8)
    Assert.Equal(-1.0, result.FinalState[1], 1e-8)
    Assert.Equal(0, result.Events[0].EventIndex)

[<Fact>]
let ``cancel either equation without changing the callback signatures`` () =
    let token = Threading.CancellationToken(true)
    let decay = Func<float, float, float>(fun _ y -> -y)
    let rates = OdeFunction(fun _ y dy -> dy[0] <- -y[0])

    let scalar =
        Assert.Throws<OperationCanceledException>(fun () ->
            Ode.Solve(decay, 0.0, 1.0, 1.0, options = null, cancellationToken = token) |> ignore)

    let vector =
        Assert.Throws<OperationCanceledException>(fun () ->
            Ode.Solve(rates, 0.0, ReadOnlySpan<float>([| 1.0 |]), 1.0, OdeOptions(), token) |> ignore)

    Assert.Equal(token, scalar.CancellationToken)
    Assert.Equal(token, vector.CancellationToken)
