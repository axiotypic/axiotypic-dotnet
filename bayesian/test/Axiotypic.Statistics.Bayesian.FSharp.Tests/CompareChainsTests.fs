// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs the F# code in bayesian/Sampling.md, under "Find out why chains disagree".
module Axiotypic.Statistics.Bayesian.FSharp.Tests.CompareChainsTests

open System
open Xunit
open Axiotypic.Statistics.Bayesian

[<Fact>]
let ``The guide example finds flipped signs`` () =
    let model = Model()
    let a = model.Parameter("a", Normal(0., 2.))
    let b = model.Parameter("b", Normal(0., 2.))
    let product = a * b
    model.Observe("y", Normal(product, 1.), ReadOnlySpan [| 3.8; 4.4; 4.1; 3.6; 4.2; 4.0; 3.9; 4.3 |])
    let fit = model.Sample(NutsOptions 2UL)
    let comparison = model.CompareChains fit

    let advice =
        match comparison.Disagreement with
        | ChainDisagreement.RowsAgree -> comparison.Advice
        | other -> failwithf "The chains should agree about the rows, but the result was %O." other

    Assert.Contains("fix a sign", advice)
    Assert.True(comparison.ExpectedRHat.HasValue && comparison.ExpectedRHat.Value < ChainComparison.MaxRowRHat)
