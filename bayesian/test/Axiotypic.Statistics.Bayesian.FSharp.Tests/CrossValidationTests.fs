// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.CrossValidationTests

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Xunit

let private options = NutsOptions(7210UL, Chains = 2, Warmup = 100, Draws = 100)
let private checks = SamplingCheckOptions(maxRHat = 10., minEssPerChain = 0, minEbfmi = 0.)

[<Fact>]
let ``Changing one held-out visit changes its joint score but leaves the training predictions alone`` () =
    let run last =
        let values = [| -1.; 0.; 1.; last |]
        let days = [| 1.; 2.; 4.; 6. |]
        let model = Model()
        let level = model.Parameter("level", Normal(0., 1.))
        model.Observe("y", Normal(level, 1.), ReadOnlySpan<double> values)
        let predictions = ResizeArray<float * float>()
        let rebuild (split: ValidationSplit) =
            let center = split.Training values |> Array.average
            let training = Model()
            let mu = training.Parameter("level", Normal(center, 1.))
            let offsets = split.Training days
            let mean = mu + 0.25 * Expr.Constant(ReadOnlySpan offsets)
            let law = Normal(mean, 1.)
            split.PrepareJoint(
                training,
                law,
                fun draw unit ->
                    let at i = draw["level"] + 0.25 * days[unit.Rows[i]]
                    let a, b = at 0, at 1
                    if split.Fold = 8 then
                        Assert.Equal(0., center)
                        Assert.Equal<int>([ 1; 3 ], unit.Rows)
                        predictions.Add(a, b)
                    unit.NormalLogDensity(ReadOnlySpan [| a; b |], 1., 0.6)
            )

        let report =
            model.CrossValidate(
                "y",
                ReadOnlySpan [| 2; 8; 2; 8 |],
                options,
                units = [| 17; 23; 17; 23 |],
                rebuild = rebuild,
                checks = checks,
                cancellationToken = TestContext.Current.CancellationToken
            )

        Assert.True(report.IsComplete)
        Assert.Contains("Cross-validation by fold", string report)
        Assert.Contains("Total ELPD", string report)
        Assert.Equal(options.Draws * options.Chains, predictions.Count)
        Assert.Equal(23, report.Pointwise[1].Unit)
        predictions.ToArray(), report.Pointwise[1].Elpd.Value

    let before, first = run 2.
    let after, second = run 4.
    Assert.Equal<(float * float) array>(before, after)
    Assert.NotEqual(first, second)

[<Fact>]
let ``An invalid visit prediction and cancellation keep each excluded unit with its fold`` () =
    use stop = Threading.CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken)
    let model = Model()
    let mu = model.Parameter("level", Normal(0., 1.))
    model.Observe("y", Normal(mu, 1.), [| -0.5; 0.1; 0.6; 1.2 |])

    let rebuild (split: ValidationSplit) =
        let training = Model()
        let level = training.Parameter("level", Normal(0., 1.))
        split.PrepareJoint(
            training,
            Normal(level, 1.),
            fun draw unit ->
                if unit.Unit = 11 then
                    unit.NormalLogDensity(ReadOnlySpan<float>.Empty, 1., 0.6)
                else
                    unit.NormalLogDensity(ReadOnlySpan [| draw["level"] |], 1., 0.6)
        )

    let progress (item: RefitProgress) = if item.Unit = -9 && item.Status = RefitStatus.Scoring then stop.Cancel()

    let report =
        model.CrossValidate(
            "y",
            ReadOnlySpan [| 8; 8; -9; 4 |],
            options,
            units = [| 10; 11; 12; 13 |],
            rebuild = rebuild,
            checks = checks,
            progress = progress,
            cancellationToken = stop.Token
        )

    Assert.False(report.IsComplete)
    Assert.Equal(2, report.Completed)
    Assert.Equal<int>([ 8; -9; 4 ], report.Attempts |> Seq.map _.Fold)
    Assert.Equal<int>([ 10; 11; 12; 13 ], report.Pointwise |> Seq.map _.Unit)
    Assert.Equal<RefitStatus>(
        [ RefitStatus.Failed; RefitStatus.Canceled; RefitStatus.NotStarted ],
        report.Attempts |> Seq.map _.Status
    )
    Assert.IsType<ArgumentException>(report.Attempts[0].Failure) |> ignore
    Assert.All(report.Pointwise, fun unit -> Assert.False(unit.Elpd.HasValue))

[<Fact>]
let ``A regression keeps its predictor in cross-validation, single refits and influence reports`` () =
    let token = TestContext.Current.CancellationToken
    let x = [| -2.; -1.; 0.; 1.; 2.; 3. |]
    let model =
        bayes {
            let! a = parameter "a" (Normal(0., 2.))
            let! b = parameter "b" (Normal(0., 2.))
            let mean = a + b * Expr.Constant(ReadOnlySpan x)
            do! observeValues "y" (Normal(mean, 1.)) [| -1.2; -0.4; 0.3; 0.2; 1.4; 3.1 |]
        }
        |> build

    let folds = [| 0; 1; 0; 1; 0; 1 |]
    let refused =
        Assert.Throws<InvalidOperationException>(fun () ->
            model.CrossValidate("y", ReadOnlySpan folds, options, checks = checks) |> ignore)
    Assert.StartsWith("Rebuild row-dependent inputs", refused.Message)

    let report =
        model.CrossValidate(
            "y",
            ReadOnlySpan folds,
            options,
            HeldOutInputHandling.KeepAsFitted,
            units = folds,
            workers = 2,
            checks = checks,
            cancellationToken = token
        )
    Assert.True(report.IsComplete)
    Assert.Equal(2, report.Pointwise.Count)
    Assert.Contains("Each fit kept the priors and inputs of the full model", string report)

    let target = ObservationTarget("y", ReadOnlySpan [| "a"; "b"; "c"; "d"; "e"; "f" |], "measurement", "known x")
    model.IdentifyObservations target
    let full = model.Sample(options, cancellationToken = token)
    let loo = model.LogLikelihood(full, "y", token).Loo(token)
    let refit = model.LeaveOut(loo, 5, HeldOutInputHandling.KeepAsFitted)
    let fit =
        refit.Training.Sample(NutsOptions(7305UL, Chains = 2, Warmup = 100, Draws = 100), cancellationToken = token)
    Assert.True(Double.IsFinite(refit.LogPredictiveDensity(fit, token)))

    let quantity = InfluenceTarget(target, "b", "change per unit of x")
    let influence (build: RefitSplit -> RefitModel) =
        loo.Influence(
            full,
            quantity,
            ReadOnlySpan [| "f" |],
            NutsOptions(7300UL, Chains = 2, Warmup = 100, Draws = 100),
            Func<_, _> build,
            checks = checks,
            cancellationToken = token
        )
    let kept = influence (fun split -> model.LeaveOut(split, HeldOutInputHandling.KeepAsFitted))
    let omitted = Assert.IsType<ElementSummary> kept.Rows[0].Omitted
    Assert.Equal(fit["b"].Summary().Mean, omitted.Mean)
    let plain = influence (fun split -> model.LeaveOut split)
    Assert.Equal(RefitStatus.Failed, plain.Rows[0].Attempt.Status)

    let flagged =
        model.RefitFlagged(loo, NutsOptions(7300UL), HeldOutInputHandling.KeepAsFitted, workers = 2, checks = checks)
    Assert.True(flagged.IsComplete)
