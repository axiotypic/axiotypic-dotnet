// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.RefitTests

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Xunit

let private token () = TestContext.Current.CancellationToken

[<Fact>]
[<Trait("Tier", "Slow")>]
let ``The training center, intercept draws and predictions survive a change to the omitted measurement`` () =
    let x = [| -2.; -1.; 0.; 1.; 2.; 3. |]
    let noise = [| 1.; 1.; 1.; 1.; 1.; 0.35 |]
    let settings seed = NutsOptions(seed, Chains = 4, Warmup = 500, Draws = 2000)

    let rebuild (split: RefitSplit) =
        let training = split.Training x
        let center = Array.average training
        Assert.Equal(0., center)
        let model = Model()
        let mu = model.Parameter("intercept", Normal(0., 1.))
        let fitted = mu + 0.5 * (Expr.Constant(ReadOnlySpan training) - center)
        let prediction = model.Deterministic("prediction", mu + 0.5 * (Array.exactlyOne (split.HeldOut x) - center))
        split.Prepare(model, Normal(fitted, 1.), Normal(prediction, 0.35))

    let run last =
        let model = Model()
        let mu = model.Parameter("intercept", Normal(0., 1.))
        let mean = mu + 0.5 * (Expr.Constant(ReadOnlySpan x) - Array.average x)
        model.Deterministic("prediction", mu + 0.5 * (3. - Array.average x)) |> ignore
        let law = Normal(mean, Expr.Constant(ReadOnlySpan noise))
        model.Observe("y", law, [| -1.; -0.5; 0.; 0.5; 1.; last |])
        let target = ObservationTarget("y", ReadOnlySpan [| "a"; "b"; "c"; "d"; "e"; "f" |], "measurement", "known x")
        model.IdentifyObservations target
        let full = model.Sample(settings 7140UL, cancellationToken = token ())
        let original = model.LogLikelihood(full, "y", token ()).Loo(token ())
        let result = original.RefitFlagged(settings 7150UL, rebuild, workers = 2, cancellationToken = token ())
        let attempt = result.Attempts |> Seq.find (fun a -> a.Original.Unit = 5)
        Assert.Equal(7155UL, attempt.Options.Seed)
        Assert.True(attempt.Original.HasWarning)
        Assert.Equal(RefitStatus.Succeeded, attempt.Status)
        Assert.True((nonNull attempt.Check).Passed)
        Assert.True(result.Score.Pointwise[5].IsExactRefit)
        let refit = rebuild (original.LeaveOut 5)
        let fit = refit.Training.Sample(attempt.Options, cancellationToken = token ())
        let score = refit.LogPredictiveDensity(fit, token ())
        Assert.Equal(score, attempt.Elpd.Value)
        let quantity = InfluenceTarget(target, "prediction", "expected measurement at x = 3")
        let influence =
            original.Influence(
                full,
                quantity,
                ReadOnlySpan [| "f" |],
                settings 7150UL,
                rebuild,
                cancellationToken = token ()
            )
        let row = Assert.Single influence.Rows
        Assert.True(row.Attempt.Original.HasWarning)
        Assert.False(row.Attempt.Elpd.HasValue)
        Assert.Equal(fit["prediction"].Summary().Mean, (nonNull row.Omitted).Mean)
        Assert.Equal((nonNull row.Omitted).Mean - influence.Full.Mean, row.Change.Value)

        // The squared likelihood is proportional to a density with half the observation variance.
        let density variance = exp (-0.5 * (last - 1.5) ** 2. / variance) / sqrt (2. * Math.PI * variance)
        let expected = density (1. / 6. + 0.35 ** 2.)
        let second = density (1. / 6. + 0.35 ** 2. / 2.) / (0.7 * sqrt Math.PI)
        Assert.Equal(expected, exp score, 5. * sqrt ((second - expected * expected) / 500.))
        fit, score

    let first, firstScore = run 2.25
    let second, secondScore = run 2.5
    Assert.Equal<double>(first["intercept"].Draws(), second["intercept"].Draws())
    Assert.Equal<double>(first["prediction"].Draws(), second["prediction"].Draws())
    Assert.NotEqual(firstScore, secondScore)

[<Fact>]
let ``Canceling an automatic refit keeps the nonconsecutive group keys and the original warnings`` () =
    let model = Model()
    let mu = model.Parameter("mu", Normal(0., 1.))
    model.Observe("y", Normal(mu, 1.), [| 0.; 1.; 2.; 3. |])
    let fit = model.Sample(NutsOptions(17UL, Chains = 1, Warmup = 30, Draws = 3), cancellationToken = token ())
    let terms = model.LogLikelihood(fit, "y", token ())
    let score = terms.ByGroup(ReadOnlySpan [| 80; -4; 80; 99 |]).Loo(token ())
    let refit = model.LeaveOut(score, 80)
    Assert.Equal<int>([ 1; 3 ], refit.Split.TrainingRows)
    Assert.Equal<int>([ 0; 2 ], refit.Split.HeldOutRows)
    use stop = Threading.CancellationTokenSource.CreateLinkedTokenSource(token ())
    let progress (p: RefitProgress) = if p.Status = RefitStatus.Running then stop.Cancel()
    let result = model.RefitFlagged(score, NutsOptions 7160UL, progress = progress, cancellationToken = stop.Token)
    Assert.Equal<int>([ 80; -4; 99 ], result.Attempts |> Seq.map _.Original.Unit)
    Assert.Equal(RefitStatus.Canceled, result.Attempts[0].Status)
    Assert.Equal(RefitStatus.NotStarted, result.Attempts[1].Status)
    Assert.Same(score, result.Score)
    Assert.False(result.IsComplete)
    Assert.Contains("NotStarted", string result)
    Assert.Contains("Total ELPD", string result)

[<Fact>]
let ``A progress function that throws leaves the scores alone and the report says so`` () =
    let model = Model()
    let mu = model.Parameter("mu", Normal(0., 1.))
    model.Observe("y", Normal(mu, 1.), [| 0.; 1.; 2.; 3. |])
    let options = NutsOptions(7170UL, Chains = 2, Warmup = 100, Draws = 100)
    let limits = SamplingCheckOptions(maxRHat = 10., minEssPerChain = 0, minEbfmi = 0.)
    let folds = [| 1; 1; 2; 2 |]
    let quiet = model.CrossValidate("y", ReadOnlySpan folds, options, checks = limits, cancellationToken = token ())
    let progress (_: RefitProgress) = failwith "display closed"
    let report =
        model.CrossValidate(
            "y",
            ReadOnlySpan folds,
            options,
            checks = limits,
            progress = progress,
            cancellationToken = token ()
        )
    Assert.True(report.IsComplete)
    Assert.Equal(quiet.Elpd, report.Elpd)
    Assert.Null quiet.ProgressFailure
    match report.ProgressFailure with
    | null -> Assert.Fail "The report lost the exception."
    | error -> Assert.Equal("display closed", error.Message)
    Assert.Contains("progress callback threw", string report)

[<Fact>]
let ``Selected rows retain their names and full mean after cancellation`` () =
    let model = Model()
    let mu = model.Parameter("mu", Normal(0., 1.))
    model.Observe("y", Normal(mu, 1.), [| 1.; 1.; 2.; 3. |])
    let observations = ObservationTarget("y", ReadOnlySpan [| "a"; "b"; "c"; "d" |], "measurement", "common mean")
    model.IdentifyObservations observations
    let options seed = NutsOptions(seed, Chains = 2, Warmup = 100, Draws = 100)
    let full = model.Sample(options 71UL, cancellationToken = token ())
    let score = model.LogLikelihood(full, "y", token ()).Loo(token ())
    let target = InfluenceTarget(observations, "mu", "mean measurement")
    let limits = SamplingCheckOptions(maxRHat = 10., minEssPerChain = 0, minEbfmi = 0.)
    use stop = Threading.CancellationTokenSource.CreateLinkedTokenSource(token ())
    let progress (item: RefitProgress) = if item.Status = RefitStatus.Estimating then stop.Cancel()
    let report =
        score.Influence(
            full,
            target,
            ReadOnlySpan [| "b"; "a" |],
            options 7150UL,
            (fun split -> model.LeaveOut split),
            checks = limits,
            progress = progress,
            cancellationToken = stop.Token
        )
    Assert.Equal(full["mu"].Summary().Mean, report.Full.Mean)
    Assert.Contains("Full mean of mu", string report)
    Assert.Contains("Warning:", string report)
    Assert.Equal<string>([ "b"; "a" ], report.Rows |> Seq.map _.RowKey)
    Assert.Equal(RefitStatus.Canceled, report.Rows[0].Attempt.Status)
    Assert.Equal(RefitStatus.NotStarted, report.Rows[1].Attempt.Status)
    for row in report.Rows do
        Assert.False(row.Change.HasValue)
        Assert.Null(row.Omitted)
        Assert.False(row.Attempt.Elpd.HasValue)
