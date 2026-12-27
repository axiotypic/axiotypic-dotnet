// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.QuantityTests

open System
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Xunit

/// QuantityTests.cs makes the same choices with LINQ, and expects the same names and positions.
[<Fact>]
let ``Seq chooses quantities`` () =
    let school = Dimension("school", [| "A"; "B"; "C" |])

    let model =
        bayes {
            let! mu = parameter "mu" (Normal(0., 1.))
            let! theta = parameterOn "theta" school (Normal(mu, 1.))
            let! shift = parameterOn "shift" (Dimension("item", 2)) (HalfNormal 1.)
            let! _ = deterministic "double" (2. * theta)
            let mean = theta + Functions.Sum shift
            do! observeValues "y" (Normal(mean, 1.)) [| 0.4; -0.7; 0.2 |]
        }
        |> build

    let draws = model.SamplePrior(5, 1UL, TestContext.Current.CancellationToken)
    let named names (quantity: ElementDraws) = List.contains quantity.Variable.Name names
    let chosen = draws.Quantities |> Seq.filter (named [ "mu"; "theta" ]) |> Seq.toList

    Assert.Equal<(string * int) list>(
        [ "mu", 0; "theta[A]", 0; "theta[B]", 1; "theta[C]", 2 ],
        chosen |> List.map (fun quantity -> quantity.Name, quantity.Element)
    )

    let one = draws.Quantities |> Seq.find (fun quantity -> quantity.Name = "theta[B]")
    Assert.Same(draws, one.Source)
    Assert.Equal<double>(draws["theta"].Draws 1, one.Draws())
    let borrowed = Array.zeroCreate 5
    one.ChainValues(0).FlattenTo(Span borrowed)
    Assert.Equal<double>(one.Draws(), borrowed)

    let rest =
        draws.Quantities
        |> Seq.except chosen
        |> Seq.filter (fun quantity -> not quantity.Variable.IsDeterministic)
        |> Seq.map _.Name

    Assert.Equal<string>([ "shift[0]"; "shift[1]" ], rest)
