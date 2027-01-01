// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.DifferentiationTests

open System
open Axiotypic.Numerics.AutomaticDifferentiation
open Axiotypic.Numerics.Optimization
open Xunit

[<Fact>]
let ``a binary loss seeds the reverse pass for an SGD step`` () =
    let graph = DifferentiationGraph()
    let x = graph.Input(2, 1)
    let w = graph.Parameter(1, 1)
    let b = graph.Parameter(1, 1)
    let plan = graph.Compile<double>(graph.Add(graph.MatMul(x, w), b))
    let state = Optimizers.Sgd(0.1).Start(ReadOnlySpan<double>([| 0.; 0. |]))
    let workspace = Array.zeroCreate<double> plan.WorkspaceLength
    let pass = plan.Forward(ReadOnlySpan<double>([| -1.; 1. |]), state.Parameters, workspace.AsSpan())
    let seed = Array.zeroCreate<double> 2
    let loss = Losses.BinaryCrossEntropyFromLogits(pass.Output, ReadOnlySpan<int>([| 0; 1 |]), seed.AsSpan())
    let gradients = pass.Backward(ReadOnlySpan<double>(seed))
    Assert.Equal(log 2., loss)
    Assert.Equal<double>([| -0.5; 0. |], gradients.Parameters.ToArray())
    state.Step(gradients.Parameters) |> ignore
    Assert.Equal<double>([| 0.05; 0. |], state.Parameters.ToArray())

[<Fact>]
let ``one parameter used twice has a single accumulated derivative`` () =
    let graph = DifferentiationGraph()
    let p = graph.Parameter(1, 2)
    let plan = graph.Compile<single>(graph.Sum(graph.Multiply(p, p)))
    let workspace = Array.zeroCreate<single> plan.WorkspaceLength
    let pass = plan.Forward(ReadOnlySpan<single>.Empty, ReadOnlySpan<single>([| 2.f; -3.f |]), workspace.AsSpan())
    Assert.Equal(13.f, pass.Output[0])
    Assert.Equal<single>([| 4.f; -6.f |], pass.Backward().Parameters.ToArray())

[<Fact>]
let ``a default evaluation has no output and asks for a forward pass`` () =
    Assert.Equal(0, Evaluation<double>().Output.Length)
    Assert.Equal(0, Evaluation<single>().Output.Length)

    let asksForForward (backward: unit -> unit) =
        let error = Assert.Throws<InvalidOperationException>(backward)
        Assert.Contains("DifferentiationPlan<T>.Forward", error.Message)

    asksForForward (fun () -> Evaluation<double>().Backward().Parameters.Length |> ignore)
    asksForForward (fun () ->
        Evaluation<single>().Backward(ReadOnlySpan<single>([| 1.f |])).Parameters.Length |> ignore)
