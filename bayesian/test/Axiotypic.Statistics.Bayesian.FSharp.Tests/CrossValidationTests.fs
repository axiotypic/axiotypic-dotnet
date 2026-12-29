// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.CrossValidationTests

open System
open Axiotypic.Statistics.Bayesian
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
