// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.ElasticNetTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Xunit

// The second column repeats the first with the opposite sign, and the third is constant.
let private features =
    let values =
        [|
            for x in [ 1.; 2.; 3.; 6. ] do
                yield! [ x; -x; 7. ]
        |]
    Tensor.Create(values, ReadOnlySpan<nativeint>([| 4n; 3n |]))

let private targets = [| 2.; 5.; 5.; 12. |]

[<Fact>]
let ``a penalty can remove a repeated column and a constant one`` () =
    // The means are 3 and 6. Then Σ(x − x̄)² = 14 and Σ(x − x̄)(y − ȳ) = 27. The lasso slope of x is (27 − 6) / 14. The first
    // two columns share it, so compare the difference of their slopes.
    let lasso = Regressors.Lasso(penalty = 6.).Fit(features, targets)
    let slopes = lasso.Slopes.ToArray()
    Assert.Equal(1.5, slopes[0] - slopes[1], 6)
    Assert.Equal(0., slopes[2])
    Assert.Equal(1.5, lasso.Intercept, 6)
    Assert.True(lasso.ErrorBound <= 1e-6)

    // With both penalties, two opposite slopes of size w cost less than one of 2w. Each solves 27 − 2 × 14w = 3 + 3w.
    let net = Regressors.ElasticNet(penalty = 6., l1Ratio = 0.5).Fit(features, targets)
    let slopes = net.Slopes.ToArray()
    Assert.Equal(24. / 31., slopes[0], 5)
    Assert.Equal(-24. / 31., slopes[1], 5)
    Assert.Equal(0., slopes[2])
    Assert.Equal((6., 0.5), (net.Penalty, net.L1Ratio))

    let predictions = net.Predict features
    Assert.Equal(6. - 2. * 48. / 31., predictions[0], 5)

[<Fact>]
let ``a search chooses the penalty with scales from the training rows`` () =
    let plan (struct (penalty, ratio)) =
        Pipeline.Start(Transforms.Standardize()).Then(Regressors.ElasticNet(penalty, ratio)) :> IRegressor<_>

    let grid = SearchSpace.Grid([ 0.1; 1000. ]).Cross([ 0.5; 1. ], fun penalty ratio -> struct (penalty, ratio))
    let scores = ValidationScores ValidationScore.RootMeanSquaredError
    let split = Splits.KFold(folds = 4)

    let search = Validation.SelectBest(scores, grid, plan, features, targets, split)

    Assert.Equal<struct (float * float) seq>(
        [ struct (0.1, 0.5); struct (0.1, 1.); struct (1000., 0.5); struct (1000., 1.) ],
        search.Settings
    )

    let best = search.Result.BestIndex
    let struct (penalty, _) = search.Settings[best]
    Assert.Equal(0.1, penalty)

    let options = FitOptions(Seed = search.Seed)
    let report = Validation.CrossValidate(plan search.Settings[best], features, targets, split, options)
    Assert.Equal(report.PooledScore, search.Result.Scores[best].PooledScore, 12)

    // The largest penalty leaves the mean of the other three rows.
    let mean = Validation.CrossValidate(plan (struct (1000., 1.)), features, targets, split)
    Assert.Equal(22. / 3., mean.Predictions[0], 12)

[<Fact>]
let ``invalid settings and a canceled token stop a fit`` () =
    Assert.Throws<ArgumentOutOfRangeException>("penalty", fun () -> Regressors.Lasso 0. |> ignore) |> ignore

    Assert.Throws<ArgumentOutOfRangeException>("l1Ratio", fun () -> Regressors.ElasticNet(1., 2.) |> ignore) |> ignore

    Assert.Throws<OperationCanceledException>(fun () ->
        Regressors.Lasso(1.).Fit(features, targets, cancellationToken = CancellationToken(true)) |> ignore)
    |> ignore

    let limited = Regressors.ElasticNet(penalty = 6., l1Ratio = 0.5, maxIterations = 1)
    let error = Assert.Throws<InvalidOperationException>(fun () -> limited.Fit(features, targets) |> ignore)
    Assert.Contains("at iteration 1.", error.Message)
