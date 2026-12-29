// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ForecastValidationTests

open System
open Xunit
open Axiotypic.Statistics.Bayesian

let private settings = NutsOptions(72240UL, Chains = 2, Warmup = 100, Draws = 100)
let private checks = SamplingCheckOptions(maxRHat = 10., minEssPerChain = 0, minEbfmi = 0.)

let private series (values: float array) =
    let model = Model()
    let mu = model.Parameter("mu", Normal(0., 1.))
    model.Observe("y", Normal(mu, 1.), ReadOnlySpan values)
    let keys = Array.init values.Length (fun i -> $"t{i + 1}")
    model.IdentifyObservations(ObservationTarget("y", ReadOnlySpan keys, "reading", "history", "two days"))
    model

[<Fact>]
let ``Only a cutoff after the changed reading can use it to center the forecast`` () =
    let run sixth =
        let y = [| -0.5; 0.2; 0.1; 0.5; 0.9; sixth; 0.2; 0.3; 0.4; 0.7 |]
        let centers = ResizeArray<float>()
        let rebuild (split: ValidationSplit) =
            let history = split.Training y
            Assert.Equal<float>(y[.. split.Fold - 1], history)
            let center = Array.average history
            centers.Add center
            let training = Model()
            let mu = training.Parameter("mu", Normal(center, 1.))
            let law = Normal(mu, 1.)
            split.Prepare(training, law, law)

        let report =
            (series y)
                .ValidateForecastsAt(
                    "y",
                    2,
                    ReadOnlySpan [| 3; 4; 7 |],
                    settings,
                    rebuild,
                    checks = checks,
                    cancellationToken = TestContext.Current.CancellationToken
                )
        Assert.True(report.IsComplete)
        Assert.Contains("Total ELPD", string report)
        Assert.Contains("no standard error", string report)
        Assert.Equal<string>([ "t3"; "t4"; "t7" ], report.Attempts |> Seq.map _.Origin)
        centers, report.Attempts

    let before, original = run -1.
    let after, changed = run 2.
    for i in 0..1 do
        Assert.Equal(before[i], after[i])
        Assert.Equal<float>(nonNull original[i].Predictions, nonNull changed[i].Predictions)
        Assert.Equal(original[i].Streams, changed[i].Streams)
    Assert.Equal(original[0].Elpd, changed[0].Elpd)
    Assert.NotEqual(original[1].Elpd, changed[1].Elpd)
    Assert.NotEqual(before[2], after[2])
    Assert.NotEqual((nonNull original[2].Predictions)[0], (nonNull changed[2].Predictions)[0])

[<Fact>]
let ``Failed and canceled forecasts keep their recorded cutoffs and future keys`` () =
    use stop = Threading.CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken)
    let model = series [| -0.5; 0.2; 0.1; 0.5; 0.9; -1.; 0.2; 0.3; 0.4; 0.7 |]
    let rebuild (split: ValidationSplit) =
        if split.Fold = 4 then invalidOp "No transform for this history."
        let training = Model()
        let mu = training.Parameter("mu", Normal(0., 1.))
        let law = Normal(mu, 1.)
        split.Prepare(training, law, law)

    let progress (item: RefitProgress) = if item.Unit = 6 && item.Status = RefitStatus.Scoring then stop.Cancel()

    let report =
        model.ValidateForecastsAt(
            "y",
            2,
            ReadOnlySpan [| 2; 4; 6; 8 |],
            settings,
            rebuild,
            minimumEffectiveSampleSize = 200.,
            checks = checks,
            progress = progress,
            cancellationToken = stop.Token
        )
    Assert.False(report.IsComplete)
    Assert.False(report.StandardError.HasValue)
    Assert.Equal<RefitStatus>(
        [ RefitStatus.Succeeded; RefitStatus.Failed; RefitStatus.Canceled; RefitStatus.NotStarted ],
        report.Attempts |> Seq.map _.Status
    )
    Assert.Equal<int>([ 2; 4; 6; 8 ], report.Attempts |> Seq.map _.TrainingCutoff)
    Assert.Equal<string>([ "t7"; "t8" ], report.Attempts[2].Keys)
    Assert.Equal("t2", report.Attempts[2].SourceOrigin)
    Assert.NotNull(report.Attempts[2].Weights)
    Assert.NotNull(report.Attempts[2].RefitReason)
    Assert.False(report.Attempts[2].IsReplacement)
    for attempt in report.Attempts |> Seq.skip 1 do
        Assert.Null(attempt.Predictions)
        Assert.False(attempt.Elpd.HasValue)
