// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.NumericInputTests

open System
open System.Numerics.Tensors
open Axiotypic.Statistics.Modeling
open Xunit
open Axiotypic.Statistics.GaussianProcesses
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp

let private density (model: Model) =
    let target = model.Compile()
    let gradient = Array.zeroCreate<float> target.CoordinateCount
    let value = target.Evaluate(ReadOnlySpan<float>(Array.create target.CoordinateCount 0.3), Span<float>(gradient))
    Array.append [| value |] gradient

let private observed observe =
    let model = Model()
    observe model (Normal(model.Parameter("mean", Normal(0., 1.)), Expr.FromDouble 1.5))
    density model

let private floats = [| 0.5; 2.; -3. |]
let private singles = [| 0.5f; 2.f; -3.f |]
let private decimals = [| 0.5m; 2m; -3m |]

[<Fact>]
let ``each Observe accepts floats and other numbers`` () =
    // An array of floats needs no span. For another type, F# needs the span.
    let expected = observed (fun model prior -> model.Observe("y", prior, floats))
    Assert.Equal<float>(expected, observed (fun model prior -> model.Observe("y", prior, [| 0.5; 2.; -3. |])))
    Assert.Equal<float>(expected, observed (fun model prior -> model.Observe("y", prior, ReadOnlySpan singles)))
    Assert.Equal<float>(expected, observed (fun model prior -> model.Observe("y", prior, ReadOnlySpan decimals)))
    Assert.Equal<float>(expected, observed (fun model prior -> model.Root.Observe("y", prior, floats)))
    Assert.Equal<float>(expected, observed (fun model prior -> model.Root.Observe("y", prior, ReadOnlySpan singles)))

[<Fact>]
let ``an update accepts floats and other numbers`` () =
    let model = Model()
    model.Observe("y", Normal(model.Parameter("mean", Normal(0., 1.)), Expr.FromDouble 1.), floats)
    let fit = model.Sample(NutsOptions(3UL, Chains = 1, Warmup = 50, Draws = 50))
    let weights observe =
        let update = fit.BeginUpdate()
        let mean = update.Retain "mean"
        observe update (Normal(mean, Expr.FromDouble 1.))
        update.Update().Weights()
    let expected = weights (fun update prior -> update.Observe("next", prior, floats))
    Assert.Equal<float>(expected, weights (fun update prior -> update.Observe("next", prior, ReadOnlySpan decimals)))

[<Fact>]
let ``observeNumeric matches observeValues and copies its array`` () =
    let program step =
        build (
            bayes {
                let! mean = parameter "mean" (Normal(0., 1.))
                do! step (Normal(mean, Expr.FromDouble 1.5))
            }
        )
    let expected = density (program (fun prior -> observeValues "y" prior floats))
    Assert.Equal<float>(expected, density (program (fun prior -> observeNumeric "y" prior decimals)))
    let changed = Array.copy singles
    let step = observeNumeric "y" (Normal(0., 1.)) changed
    Array.Clear changed
    let values = observeValues "y" (Normal(0., 1.)) floats
    let withStep step =
        density (
            build (
                bayes {
                    let! _ = parameter "mean" (Normal(0., 1.))
                    do! step
                }
            )
        )
    Assert.Equal<float>(withStep values, withStep step)
    Assert.Throws<ArgumentException>(
        "observed",
        fun () -> withStep (observeNumeric "y" (Normal(0., 1.)) [| nanf |]) |> ignore
    )

[<Fact>]
let ``Constant accepts floats and other numbers`` () =
    let expected = observed (fun model prior -> model.Observe("y", Normal(Expr.Constant floats, 1.), floats))
    let mean = Expr.Constant(ReadOnlySpan singles)
    Assert.Equal<float>(expected, observed (fun model prior -> model.Observe("y", Normal(mean, 1.), floats)))
    Assert.Equal(1, Expr.Constant(3.).Length)

[<Fact>]
let ``fixed conditioning accepts floats and other numbers`` () =
    let x, y = [| 0.; 1.; 3. |], [| 1.; -1.; 2. |]
    let xs, ys = [| 0; 1; 3 |], [| 1m; -1m; 2m |]
    let expected = GaussianProcess.Condition(x, y, 1., 1., 0.5, kernel = GaussianProcessKernel.Matern32)
    // F# does not see a static extension member from C#, so it names the class.
    let actual =
        GaussianProcessExtensions.Condition(
            ReadOnlySpan xs,
            ReadOnlySpan ys,
            1.,
            1.,
            0.5,
            kernel = GaussianProcessKernel.Matern32
        )
    Assert.Equal(expected.LogMarginalLikelihood, actual.LogMarginalLikelihood)
    Assert.Equal<float>(expected.Predict(x), expected.Predict(ReadOnlySpan xs))
    let check joint (a: GaussianProcessPrediction) (b: GaussianProcessPrediction) =
        Assert.Equal<bool>(joint, a.HasCovariance)
        Assert.Equal<bool>(joint, b.HasCovariance)
        Assert.Equal<float>(a.Mean.ToArray(), b.Mean.ToArray())
        Assert.Equal<float>(a.Variance.ToArray(), b.Variance.ToArray())
    check false (expected.PredictLatent(x)) (expected.PredictLatent(ReadOnlySpan xs))
    check false (expected.PredictObservations(x)) (expected.PredictObservations(ReadOnlySpan xs))
    check true (expected.PredictJointLatent(x)) (expected.PredictJointLatent(ReadOnlySpan xs))
    check true (expected.PredictJointObservations(x)) (expected.PredictJointObservations(ReadOnlySpan xs))

[<Fact>]
let ``process declarations accept floats and other numbers`` () =
    let one = Expr.FromDouble 1.
    let x, xs = [| 0.; 1.; 3. |], [| 0; 1; 3 |]
    let model = Model()
    let first = model.GaussianProcess("first", x, one, one, jitter = 1e-9)
    let second = model.GaussianProcess("second", ReadOnlySpan xs, one, one, jitter = 1e-9)
    model.Observe("a", Normal(first.At(x), one), floats)
    let mean = second.At(ReadOnlySpan xs)
    model.Observe("b", Normal(mean, one), floats)
    model.ObserveGaussianProcess("c", x, floats, one, one, one, jitter = 1e-9)
    model.ObserveGaussianProcess("d", ReadOnlySpan xs, ReadOnlySpan singles, one, one, one, jitter = 1e-9)
    let draws = model.SamplePrior(4, 9UL)
    let means = model.PredictExpectedResponse(draws)
    Assert.Equal<float>(means["c"].Draws(1), means["d"].Draws(1))
    let expected = model.PredictGaussianProcess("c", draws, x)
    let actual = model.PredictGaussianProcess("c", draws, ReadOnlySpan xs)
    Assert.Equal<float>(expected["mean"].Draws(2), actual["mean"].Draws(2))
    let gradient = density model
    // Both curves have the same data and start at the same point, so their gradients match.
    Assert.Equal<float>(gradient[1..3], gradient[4..6])

[<Fact>]
let ``distribution arguments accept floats and expressions in either order`` () =
    let spread (scale: float) = HalfNormal scale
    let model = Model()
    let scale = model.Parameter("scale", spread 1.)
    let mu = model.Parameter("mu", Normal(0., scale))
    let shape = model.Parameter("shape", LogNormal(mu, 0.5))
    let rate = model.Parameter("rate", Beta(shape, 8.))
    let trials = ReadOnlySpan<int>([| 10 |])
    model.Outcome("counts", BetaBinomial(2., shape), trials)
    model.Outcome("hits", Binomial rate, trials)
    model.Outcome("events", Poisson scale, 1)
    let draws = model.SamplePrior(4, 13UL)
    let means = model.PredictExpectedResponse(draws)
    Assert.Equal<float>(draws["scale"].Draws(0), means["events"].Draws(0))

    Assert.Throws<ArgumentOutOfRangeException>("beta", fun () -> Beta(shape, nan) |> ignore) |> ignore
    Assert.Throws<ArgumentOutOfRangeException>("mean", fun () -> Normal(infinity, scale) |> ignore) |> ignore
    Assert.Throws<ArgumentOutOfRangeException>("rate", fun () -> Poisson nan |> ignore) |> ignore

[<Fact>]
let ``Likelihood expressions accept numeric inputs and return one term per row`` () =
    let values = ReadOnlySpan [| 1m; 2m |]
    let ranges = ReadOnlySpan [| CountRange 0; CountRange(1, 2) |]
    let trials = Response.Binomial(ReadOnlySpan<int>([| 1; 2 |]), 3)
    let counts = Response.Multinomial(ReadOnlySpan<int array>([| [| 1; 2 |]; [| 0; 0 |] |]))
    let shapes = [| 1.; 2. |] |> Array.map DistributionInput.FromDouble
    let loadings = [| [| Expr.FromDouble 1. |]; [| Expr.FromDouble 2. |] |]
    let joint = MultivariateNormal.FromFactors(Expr.FromDouble 0., ReadOnlySpan loadings, Expr.FromDouble 1.)
    let matrix = ReadOnlyTensorSpan<float>([| 1.; nan; 0.; -1. |], ReadOnlySpan [| 2n; 2n |])
    Assert.Equal(2, Normal(0., 1.).LogDensities(values).Length)
    Assert.Equal(2, Normal(0., 1.).LogDensities([| 1.; 2. |]).Length)
    Assert.Equal(2, Poisson(1.).LogProbabilities(Response.Poisson(ReadOnlySpan<int>([| 1; 2 |]))).Length)
    Assert.Equal(2, Poisson(1.).LogProbabilities(ranges).Length)
    Assert.Equal(2, Binomial(0.5).LogProbabilities(trials).Length)
    Assert.Equal(2, DirichletMultinomial(shapes).LogProbabilities(counts).Length)
    Assert.Equal(2, joint.LogDensities(matrix).Length)

let private absent<'T when 'T: not struct> = Unchecked.defaultof<'T>

[<Fact>]
let ``a null array is refused under the name of the argument`` () =
    let normal = Normal(0., 1.)
    let one = Expr.FromDouble 1.
    let refuses name (action: unit -> obj) = Assert.Throws<ArgumentNullException>(name, Func<obj>(action)) |> ignore
    refuses "observed" (fun () -> observeValues "y" normal absent)
    refuses "observed" (fun () -> observeNumeric "y" normal absent<int array>)
    refuses "observed" (fun () -> observeLogLikelihoods "y" one LikelihoodKind.Density absent)
    refuses "observed" (fun () -> observeLogLikelihoodsWithTrials "y" one LikelihoodKind.Probability absent [| 1 |])
    refuses "trials" (fun () -> observeLogLikelihoodsWithTrials "y" one LikelihoodKind.Probability [| 1. |] absent)
    refuses "observed" (fun () -> observeMultivariateNormal "y" absent absent)
    refuses "counts" (fun () -> observeExactCounts "y" (Poisson one) absent)
    refuses "counts" (fun () -> observeCountRanges "y" (Poisson one) absent)
    refuses "trials" (fun () -> outcomeSuccesses "y" absent absent)
    refuses "trials" (fun () -> outcomeCategories "y" absent absent)
    refuses "shapes" (fun () -> dirichletMultinomial absent)
    refuses "priors" (fun () -> coefficientsByColumn "beta" absent absent None)
    refuses "varying" (fun () -> observeMixed "y" absent absent absent)
    refuses "varying" (fun () -> observeGaussianMixed "y" absent absent absent absent)
    refuses "options.Trials" (fun () ->
        outcome "y" absent absent absent { OutcomeOptions.Default with Trials = absent })
    refuses "options.Varying" (fun () ->
        outcome "y" absent absent absent { OutcomeOptions.Default with Varying = absent })
    refuses "inputs" (fun () -> gaussianProcess "f" absent one one)
    refuses "observed" (fun () -> observeGaussianProcess "y" [| 0. |] absent one one one)
    refuses "inputs" (fun () -> approximateGaussianProcess "f" absent absent one one)

[<Fact>]
let ``an invalid chain, weight or limit names the argument at fault`` () =
    let none = Array.empty<float array>
    let chains = [| [| 1.; 2.; 3.; 4. |] |]

    let outOfRange name (action: unit -> unit) = Assert.Throws<ArgumentOutOfRangeException>(name, action) |> ignore

    outOfRange "chains" (fun () -> ChainDiagnostics.SplitRHat none |> ignore)
    outOfRange "chains" (fun () -> ChainDiagnostics.EffectiveSampleSize none |> ignore)
    outOfRange "chains" (fun () -> ChainDiagnostics.EffectiveSampleSize(none, chains) |> ignore)
    outOfRange "weights" (fun () -> ChainDiagnostics.EffectiveSampleSize(chains, none) |> ignore)
    outOfRange "chains" (fun () -> ChainDiagnostics.EvaluateRanks none |> ignore)
    outOfRange "chains" (fun () -> ChainDiagnostics.RankNormalizedRHat none |> ignore)
    outOfRange "chains" (fun () -> ChainDiagnostics.BulkEffectiveSampleSize none |> ignore)
    outOfRange "chains" (fun () -> ChainDiagnostics.TailEffectiveSampleSize none |> ignore)
    outOfRange "lower" (fun () -> ValueRange.Above Double.NegativeInfinity |> ignore)
    outOfRange "upper" (fun () -> ValueRange.Below Double.PositiveInfinity |> ignore)
    outOfRange "upper" (fun () -> ValueRange(Double.NegativeInfinity, Double.PositiveInfinity) |> ignore)
