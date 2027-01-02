// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Bayesian.FSharp.Tests.BothPackagesTests

open Axiotypic.Causal.Bayesian
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Regression
open Axiotypic.Statistics.Bayesian
open Xunit

let private prior = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let private options = NutsOptions(8128UL, Chains = 1, Warmup = 20, Draws = 8)

// F# leaves out the optional token even where it uses the method as a function.
[<Fact>]
let ``Each way to fit gives the same LogisticFitResult`` () =
    let comparison = TutoringStudy.compareTutoring ()
    let token = TestContext.Current.CancellationToken
    let expected: LogisticFitResult = comparison.FitLogistic token
    let fitAny: OutcomeComparison -> LogisticFitResult = LogisticFitEstimation.FitLogistic
    let fitLater: unit -> LogisticFitResult = comparison.FitLogistic

    // The groups pass at rates of 0.2, 0.4, 0.7 and 0.8, and half of the students are in each stratum.
    Assert.Equal(0.15, expected.Summary[2].Value, 1e-12)
    Assert.Equal(sqrt (173. / 32000.), expected.StandardError.Value, 1e-12)

    for result in
        [
            fitAny comparison
            fitLater ()
            yield! [ comparison ] |> List.map _.FitLogistic()
            LogisticFitEstimation.FitLogistic(comparison, token)
        ] do
        Assert.Equal(expected.StandardError, result.StandardError)
        Assert.Equal(expected.ToString(), result.ToString())

[<Fact>]
let ``Each way to sample gives the same LogisticSamplingResult`` () =
    let comparison = TutoringStudy.compareTutoring ()
    let token = TestContext.Current.CancellationToken
    let expected: LogisticSamplingResult = comparison.SampleLogistic(prior, options, token)
    let sample: OutcomeComparison -> LogisticSamplingResult = _.SampleLogistic(prior, options)
    let draws = expected.Posterior["difference"].Draws()

    Assert.Equal(options.Draws, draws.Length)

    for result in [ sample comparison; LogisticEstimation.SampleLogistic(comparison, prior, options, token) ] do
        Assert.Equal<float>(draws, result.Posterior["difference"].Draws())
        Assert.Equal(expected.ToString(), result.ToString())
