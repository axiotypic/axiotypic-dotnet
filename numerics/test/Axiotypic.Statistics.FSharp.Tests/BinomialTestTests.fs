// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.BinomialTestTests

open System
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``The exact binomial test reports the proportion and names the tail`` () =
    let test = BinomialTest.Exact(3, 4, 0.25, ExactTail.ProbabilityOrder)
    Assert.Equal((3, 4, 0.75), (test.Successes, test.Trials, test.Proportion))
    Assert.Equal(0.25, test.NullProbability)
    Assert.Equal(ExactTail.ProbabilityOrder, test.Tail)
    Assert.Equal(13. / 256., test.PValue)

    let doubled = BinomialTest.Exact(successes = 3, trials = 4, nullProbability = 0.25, tail = ExactTail.Doubled)

    Assert.Equal(26. / 256., doubled.PValue)

[<Fact>]
let ``The exact binomial test refuses impossible counts and probabilities`` () =
    let refuses successes trials probability =
        Assert.Throws<ArgumentOutOfRangeException>(fun () ->
            BinomialTest.Exact(successes, trials, probability, ExactTail.Upper) |> ignore)
        |> ignore

    refuses 5 4 0.5
    refuses 0 0 0.5
    refuses 1 4 nan
