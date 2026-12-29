// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.LogLinearConsumerTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

// The same synthetic table as the C# consumer, with sum coding instead of treatment coding.
let private addFactor name (values: int array) (builder: DesignMatrixBuilder) =
    builder.Categorical<int>(name, ReadOnlySpan values, ReadOnlySpan [| 0; 1 |], Coding.Sum())

let private allPairs () =
    let design =
        DesignMatrixBuilder().Intercept()
        |> addFactor "a" [| 0; 0; 0; 0; 1; 1; 1; 1 |]
        |> addFactor "b" [| 0; 0; 1; 1; 0; 0; 1; 1 |]
        |> addFactor "c" [| 0; 1; 0; 1; 0; 1; 0; 1 |]

    design.Interaction("a", "b").Interaction("a", "c").Interaction("b", "c").Build()

[<Fact>]
let ``all pair means give the same probabilities as grouped logits`` () =
    let token = TestContext.Current.CancellationToken
    let observed = [| 13; 5; 9; 11; 7; 13; 7; 17 |]
    let counts = Response.Poisson(ReadOnlySpan observed)
    let joint = RegressionSpec(allPairs (), counts, Link.Log)
    let options = CountFitOptions(RankTolerance = Nullable 1e-13)
    let recorded = GeneralizedLinearModel.FitPoisson(joint, options, token)
    let poisson = recorded.GetFitOrThrow()
    Assert.Equal((7, 1), (poisson.Rank, poisson.DegreesOfFreedom))
    let means = [| 12.; 6.; 10.; 10.; 8.; 12.; 6.; 18. |]

    for i in 0 .. means.Length - 1 do
        Assert.Equal(means[i], poisson.FittedValues[i], 1e-8)

    // Each bit selects a pair of levels to sum over.
    for bit in [ 1; 2; 4 ] do
        for i in 0 .. observed.Length - 1 do
            if (i &&& bit) = 0 then
                let total = float (observed[i] + observed[i + bit])
                Assert.Equal(total, means[i] + means[i + bit])
                let fitted = poisson.FittedValues[i] + poisson.FittedValues[i + bit]
                Assert.Equal(total, fitted, 1e-9 * total)

    let profiles = DesignMatrixBuilder().Intercept() |> addFactor "a" [| 0; 0; 1; 1 |] |> addFactor "b" [| 0; 1; 0; 1 |]

    let data = Response.Binomial(ReadOnlySpan [| 5; 11; 13; 17 |], ReadOnlySpan [| 18; 20; 20; 24 |])
    let grouped = RegressionSpec(profiles.Build(), data, Link.Logit)
    let binomial = GeneralizedLinearModel.FitBinomial(grouped, token).GetFitOrThrow()
    Assert.Equal((3, 1), (binomial.Rank, binomial.DegreesOfFreedom))
    Assert.Equal(poisson.Deviance, binomial.Deviance, 1e-9)

    for i in 0..3 do
        let pair = poisson.FittedValues.Slice(2 * i, 2)
        Assert.Equal(pair[1] / (pair[0] + pair[1]), binomial.FittedValues[i], 1e-9)

[<Fact>]
let ``opposite empty corners can force separation`` () =
    let counts = Response.Poisson(ReadOnlySpan [| 0; 1; 1; 1; 1; 1; 1; 0 |])
    let spec = RegressionSpec(allPairs (), counts, Link.Log)
    let result = GeneralizedLinearModel.FitPoisson(spec, TestContext.Current.CancellationToken)
    Assert.IsType<Separated>(result.Value) |> ignore

[<Fact>]
let ``the grouped fit rejects a profile with no trials`` () =
    let counts = Response.Binomial(ReadOnlySpan [| 1; 0 |], ReadOnlySpan [| 2; 0 |])
    let spec = RegressionSpec(DesignMatrixBuilder(2).Intercept().Build(), counts, Link.Logit)

    Assert.Throws<ArgumentException>(
        "spec",
        fun () -> GeneralizedLinearModel.FitBinomial(spec, TestContext.Current.CancellationToken) |> ignore
    )
    |> ignore
