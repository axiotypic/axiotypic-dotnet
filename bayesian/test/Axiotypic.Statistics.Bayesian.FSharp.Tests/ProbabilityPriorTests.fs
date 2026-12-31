// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ProbabilityPriorTests

open System
open Xunit
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling

let private design = DesignMatrixBuilder().Intercept().Continuous<float>("x", [| 1.; 2.; 4. |], Center.Mean).Build()

let private profiles (values: float array) =
    let frame = DataFrame()
    frame.Add(Series.Create(values, name = "x"))
    design.Schema.Transform frame

let private prior =
    let low = BetaElicitation.FromQuantiles(struct (0.5, 0.3), struct (0.9, 0.6)).Distribution
    let chances = ReadOnlySpan [| low; BetaDistribution(4., 1.5) |]
    InducedPrior.Logit(ProfileProbabilityPrior.Create(profiles [| 1.; 4. |], chances))

let private spec = RegressionSpec(design, Response.Binomial(ReadOnlySpan<int> [| 1; 2; 3 |], 4), Link.Logit)

[<Fact>]
let ``coefficientsFromProbabilities gives the same model as C#`` () =
    let expected = Model()
    let beta = expected.Coefficients("beta", prior)
    expected.Observe("y", spec, beta) |> ignore

    let actual =
        bayes {
            let! beta = coefficientsFromProbabilities "beta" prior
            do! observe "y" spec beta
        }
        |> build

    let position = [| 0.4; -0.7 |]
    let density, gradient = evaluate expected position
    let actualDensity, actualGradient = evaluate actual position
    Assert.Equal(density, actualDensity)
    Assert.Equal<float>(gradient, actualGradient)

    // The prior is part of the density, and it is not flat.
    let flat = Model()
    flat.Observe("y", spec, flat.Coefficients("beta", design.Schema, Normal(0., 1e6))) |> ignore
    Assert.NotEqual(density, fst (evaluate flat position))

[<Fact>]
let ``each link turns the same chances into its own prior`` () =
    // The two groups start from Beta(4, 4) and Beta(4, 1). With 7 and 9 successes in 12 trials, each chance has the posterior
    // Beta(4 + 7, 4 + 5) or Beta(4 + 9, 1 + 3) for any link. The model then differs from that prior by a constant.
    let groups = DesignMatrixBuilder().Intercept().Continuous<float>("group", [| 0.; 1. |]).Build()
    let state (shapes: BetaDistribution array) = ProfileProbabilityPrior.Create(groups, ReadOnlySpan shapes)
    let before = state [| BetaDistribution(4., 4.); BetaDistribution(4., 1.) |]
    let after = state [| BetaDistribution(11., 9.); BetaDistribution(13., 4.) |]
    let links: ((ProfileProbabilityPrior -> InducedPrior) * (Expr -> Expr)) list =
        [ InducedPrior.Probit, Functions.Phi; InducedPrior.Cloglog, Functions.InverseCloglog ]
    for induce, inverse in links do
        let model =
            bayes {
                let! beta = coefficientsFromProbabilities "beta" (induce before)
                let chance = inverse (Functions.Dot(groups.AsTensorSpan(), beta.Values))
                do! observeSuccesses "y" (binomial chance) (Response.Binomial(ReadOnlySpan<int> [| 7; 9 |], 12))
            }
            |> build
        let difference point = fst (evaluate model point) - (induce after).LogDensity(ReadOnlySpan point)
        Assert.Equal(difference [| 0.; 0. |], difference [| 0.4; -0.7 |], 1e-11)
        Assert.NotEqual(
            (induce after).LogDensity(ReadOnlySpan [| 0.4; -0.7 |]),
            InducedPrior.Logit(after).LogDensity(ReadOnlySpan [| 0.4; -0.7 |]),
            0.01
        )

[<Fact>]
let ``coefficientsFromProbabilities takes a name inside a scope`` () =
    let model =
        bayes {
            let! _ = scope "group" (coefficientsFromProbabilities "beta" prior)
            return ()
        }
        |> build
    let draws = model.SamplePrior(10, 1UL)
    Assert.Equal(2, draws["group.beta"].Length)

[<Fact>]
let ``quantiles are struct tuples`` () =
    let pair = BetaElicitation.FromQuantiles(struct (0.5, 0.3), struct (0.9, 0.6))
    Assert.Equal(0.3, pair.Distribution.Quantile 0.5, 1e-10)
    Assert.Equal(0.6, pair.Distribution.Quantile 0.9, 1e-10)

    let stated = struct (0.1, 0.1), struct (0.5, 0.3), struct (0.9, 0.6)
    let (first, second, third) = stated
    let levels = BetaElicitation.FromQuantiles(first, second, third, BetaElicitationLoss.Levels)
    let values = BetaElicitation.FromQuantiles(first, second, third, BetaElicitationLoss.Values)
    Assert.True(levels.GetLoss BetaElicitationLoss.Levels < values.GetLoss BetaElicitationLoss.Levels)
    Assert.True(values.GetLoss BetaElicitationLoss.Values < levels.GetLoss BetaElicitationLoss.Values)

[<Fact>]
let ``a repeated profile and a null prior are refused`` () =
    let shapes = BetaDistribution(2., 2.)
    Assert.Throws<ArgumentException>(
        "anchors",
        fun () -> ProfileProbabilityPrior.Create(profiles [| 2.; 2. |], ReadOnlySpan [| shapes; shapes |]) |> ignore
    )
    |> ignore

    let missing =
        bayes {
            let! _ = coefficientsFromProbabilities "beta" Unchecked.defaultof<InducedPrior>
            return ()
        }
    Assert.Throws<ArgumentNullException>("prior", fun () -> build missing |> ignore) |> ignore
