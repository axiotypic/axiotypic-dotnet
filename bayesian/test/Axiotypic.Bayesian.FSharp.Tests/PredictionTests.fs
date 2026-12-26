// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.PredictionTests

open System
open Xunit
open Axiotypic.Numerics
open Axiotypic.Numerics.GaussianProcesses
open Axiotypic.Modeling
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp

let private settings = NutsOptions(11UL, Chains = 2, Warmup = 200, Draws = 100)

let private evaluate (model: Model) =
    let target = model.Compile()
    let gradient = Array.zeroCreate<float> target.CoordinateCount
    let point = Array.init target.CoordinateCount (fun i -> 0.3 - 0.1 * float (i % 5))
    let density = target.Evaluate(ReadOnlySpan<float>(point), Span<float>(gradient))
    Assert.True(Double.IsFinite density)
    density, gradient

let private same (expected: Model) (actual: Model) =
    Assert.Equal<float * float array>(evaluate expected, evaluate actual)
    let options = NutsOptions(7UL, Chains = 1, Warmup = 20, Draws = 10)
    let left = expected.Simulate(expected.Sample options, 5UL)
    let right = actual.Simulate(actual.Sample options, 5UL)
    Assert.Equal<string seq>(left.Variables |> Seq.map _.Name, right.Variables |> Seq.map _.Name)
    for variable in left.Variables do
        for i in 0 .. variable.Length - 1 do
            Assert.Equal<float>(variable.Draws(i), right[variable.Name].Draws(i))

[<Fact>]
let ``A program with a custom density and a prediction needs only bayes and build`` () =
    let program =
        bayes {
            let! rate = freeParameter "logRate"
            // The logarithm of an exponential variable with mean one, with the change of variables.
            do! addLogDensity (rate - Functions.Exp rate)
            do! outcomeValues "next" (HalfNormal(Functions.Exp rate)) 2
        }
    let model = build program
    let fit = model.Sample(NutsOptions(11UL, Chains = 4, Warmup = 500, Draws = 1000))
    let rates = fit["logRate"].Draws() |> Array.map exp
    // The mean is 1 with a standard deviation of 1, so this allows more than four standard errors for 1,000 draws.
    Assert.InRange(Array.average rates, 0.85, 1.15)
    let means = model.Predict(fit).["next"].Draws(1)
    Assert.Equal(sqrt (2. / Math.PI) * rates[5], means[5], 12)
    Assert.All(model.Simulate(fit, 12UL).["next"].Draws(), (fun x -> Assert.True(x >= 0.)))

[<Fact>]
let ``One component predicts under its own name in each scope`` () =
    let sensor readings =
        bayes {
            let! mean = parameter "mean" (Normal(0., 1.))
            let likelihood = Normal(mean, Expr.FromDouble 0.5)
            do! observeValues "y" likelihood readings
            do! outcomeValues "next" likelihood 1
        }
    let model =
        build (
            bayes {
                do! scope "first" (sensor [| 0.2; 0.4 |])
                do! scope "second" (sensor [| -1.5; -1.1 |])
            }
        )
    let fit = model.Sample settings
    let means = model.Predict fit
    for name in [ "first"; "second" ] do
        Assert.Equal<float>(fit[$"{name}.mean"].Draws(), means[$"{name}.next"].Draws())

[<Fact>]
let ``Count and regression predictions match the core`` () =
    let groups =
        GroupIndex.Create(
            Series.Create([| "a"; "b"; "a" |], name = "school", categories = CategorySet<string>([| "a"; "b" |]))
        )
    let x = Series.Create([| -1.; 0.; 1. |], name = "x")
    let design = DesignMatrixBuilder().Intercept().Continuous(x).Build()
    let hits = Response.Binomial(ReadOnlySpan<int>([| 1; 2; 3 |]), 5)
    let counts = RegressionSpec(design, hits, Link.Logit)
    let scores = Response.Gaussian(ReadOnlySpan<float>([| 1.; 2.; 4. |]))
    let offset = Offset.Fixed(ReadOnlySpan<float>([| 0.5; 0.; 1. |]))
    let gaussian = RegressionSpec(design, scores, Link.Identity, offset)
    let mixedCounts = counts.WithVarying(groups, design, Covariance.Diagonal)
    let mixedGaussian = gaussian.WithVarying(groups, design, Covariance.Diagonal)
    let spreads = GaussianGroupPrior.Diagonal(HalfNormal 1., HalfNormal 0.5)
    let sd = Expr.FromDouble 0.7
    let later = Offset.Fixed(ReadOnlySpan<float>([| 3.; 2.; 1. |]))
    let trials = [| 4; 5; 6 |]
    let source = Array.copy trials
    let countRows = PredictionRows(design, trials = source)
    source[0] <- 99
    let actual =
        build (
            bayes {
                let! free = freeParameter "free"
                let! several = freeParameterOn "several" (Dimension("site", 2))
                do! addLogDensity (Functions.Sum(-(several * several)) - free * free)
                let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
                do! observeDesign "design" design beta sd [| 1.; 2.; 3. |]
                do! outcomeBinomial "binomial" (BinomialLikelihood.FromLogit free) [| 7; 9 |]
                do! outcomeBetaBinomial "clumped" (BetaBinomial(Functions.Exp free, Expr.FromDouble 2.)) [| 7; 9 |]
                do! outcome "counts" counts countRows beta
                do! outcomeGaussian "scores" gaussian (PredictionRows(design, offset = later)) beta sd
                let! u = groupEffects "u" mixedCounts.Varying[0] spreads
                do! outcomeMixed "mixedCounts" mixedCounts (PredictionRows(design, trials = trials)) beta [| u |]
                let! v = groupEffects "v" mixedGaussian.Varying[0] spreads
                let rows = PredictionRows(design, offset = later)
                do! outcomeGaussianMixed "mixedScores" mixedGaussian rows beta sd [| v |]
            }
        )

    let expected = Model()
    let free = expected.Parameter("free")
    let several = expected.Parameter("several", Dimension("site", 2))
    expected.AddLogDensity(Functions.Sum(-(several * several)) - free * free)
    let beta = expected.Coefficients("beta", design.Schema, Normal(0., 1.))
    expected.Observe("design", design, beta, ReadOnlySpan<float>([| 1.; 2.; 3. |]), sd)
    let pair = [| 7; 9 |]
    expected.Outcome("binomial", BinomialLikelihood.FromLogit free, ReadOnlySpan<int>(pair))
    expected.Outcome("clumped", BetaBinomial(Functions.Exp free, 2.), ReadOnlySpan<int>(pair))
    expected.Outcome("counts", counts, design, beta, trials = ReadOnlySpan<int>(trials))
    expected.Outcome("scores", gaussian, design, beta, offset = later, standardDeviation = sd)
    let u = expected.GroupEffects("u", mixedCounts.Varying[0], spreads)
    let first = [| u |]
    expected.Outcome(
        "mixedCounts",
        mixedCounts,
        design,
        beta,
        ReadOnlySpan<GroupEffect>(first),
        trials = ReadOnlySpan<int>(trials)
    )
    let v = expected.GroupEffects("v", mixedGaussian.Varying[0], spreads)
    let second = [| v |]
    expected.Outcome(
        "mixedScores",
        mixedGaussian,
        design,
        beta,
        ReadOnlySpan<GroupEffect>(second),
        offset = later,
        standardDeviation = sd
    )
    same expected actual

[<Fact>]
let ``Curves match the core and keep a copy of their data`` () =
    let inputs = [| 0.; 1.; 1.5 |]
    let observed = [| 0.1; 0.2; -0.4 |]
    let length, variance, noise = Expr.FromDouble 0.8, Expr.FromDouble 1.2, Expr.FromDouble 0.3
    let kernel = GaussianProcessKernel.Matern32
    let latent = gaussianProcess "curve" inputs (CurvePrior(length, variance, kernel = kernel, jitter = 1e-3))
    let around mean = CurvePrior(lengthScale = length, variance = variance, mean = mean, kernel = kernel, jitter = 1e-3)
    let marginal mean = observeGaussianProcess "y" inputs observed (around mean) noise
    let program =
        bayes {
            let! mean = parameter "mean" (Normal(0., 1.))
            let! curve = latent
            do! observeValues "z" (Normal(curve.Values, noise)) [| 1.; 0.; 1. |]
            do! marginal mean
        }
    let actual = build program

    let expected = Model()
    let mean = expected.Parameter("mean", Normal(0., 1.))
    let curve = expected.GaussianProcess("curve", ReadOnlySpan<float>(inputs), length, variance, kernel, 1e-3)
    expected.Observe("z", Normal(curve.Values, noise), ReadOnlySpan<float>([| 1.; 0.; 1. |]))
    expected.ObserveGaussianProcess(
        "y",
        ReadOnlySpan<float>(inputs),
        ReadOnlySpan<float>(observed),
        length,
        variance,
        noise,
        mean,
        kernel,
        1e-3
    )
    same expected actual

    let before = evaluate actual
    let trials = [| 5 |]
    let step = outcomeBinomial "k" (BinomialLikelihood.FromProbability(Expr.FromDouble 1.)) trials
    inputs[0] <- 0.7
    trials[0] <- 99
    let again =
        build (
            bayes {
                let! mean = parameter "mean" (Normal(0., 1.))
                let! curve = latent
                do! observeValues "z" (Normal(curve.Values, noise)) [| 1.; 0.; 1. |]
                do! observeGaussianProcess "y" [| 0.; 1.; 1.5 |] observed (around mean) noise
                do! step
            }
        )
    Assert.Equal<float * float array>(before, evaluate again)
    Assert.Equal(5., again.Predict(again.SamplePrior(1, 1UL)).["k"].Draws()[0])

[<Fact>]
let ``The settings of a curve have the defaults of the core`` () =
    let inputs, observed = [| 0.; 1.; 1.5 |], [| 0.1; 0.2; -0.4 |]
    let variance = Expr.FromDouble 1.2
    let actual =
        build (
            bayes {
                let! length = parameter "length" (HalfNormal 1.)
                let! curve = gaussianProcess "curve" inputs (CurvePrior(length, variance))
                do! observeValues "z" (Normal(curve.Values, variance)) observed
                do! observeGaussianProcess "y" inputs observed (CurvePrior(length, variance)) (Expr.FromDouble 0.3)
            }
        )
    let expected = Model()
    let length = expected.Parameter("length", HalfNormal 1.)
    let curve = expected.GaussianProcess("curve", ReadOnlySpan<float>(inputs), length, variance)
    expected.Observe("z", Normal(curve.Values, variance), ReadOnlySpan<float>(observed))
    expected.ObserveGaussianProcess(
        "y",
        ReadOnlySpan<float>(inputs),
        ReadOnlySpan<float>(observed),
        length,
        variance,
        0.3
    )
    same expected actual

    let shifted = CurvePrior(variance, variance, mean = variance)
    Assert.Throws<ArgumentException>("prior", (fun () -> gaussianProcess "curve" inputs shifted |> ignore)) |> ignore

[<Fact>]
let ``Each step keeps a copy of its arrays`` () =
    let x = Series.Create([| -1.; 0.; 1. |], name = "x")
    let design = DesignMatrixBuilder().Intercept().Continuous(x).Build()
    let groups =
        GroupIndex.Create(
            Series.Create([| "a"; "b"; "a" |], name = "school", categories = CategorySet<string>([| "a"; "b" |]))
        )
    let mixed =
        RegressionSpec(design, Response.Gaussian(ReadOnlySpan<float>([| 1.; 2.; 4. |])), Link.Identity)
            .WithVarying(groups, design, Covariance.Diagonal)
    let one = Expr.FromDouble 1.
    let spreads = GaussianGroupPrior.Diagonal(HalfNormal 1., HalfNormal 1.)
    let program change =
        bayes {
            let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
            let! u = groupEffects "u" mixed.Varying[0] spreads
            let! other = groupEffects "other" mixed.Varying[0] spreads
            let designData, curveData, trials, effects = [| 1.; 2.; 3. |], [| 0.5; 1.; 2. |], [| 5 |], [| u |]
            let observedDesign = observeDesign "design" design beta one designData
            let curve = observeGaussianProcess "curve" [| 0.; 1.; 2. |] curveData (CurvePrior(one, one)) one
            let clumped = outcomeBetaBinomial "clumped" (BetaBinomial(one, one)) trials
            let rows = outcomeGaussianMixed "rows" mixed (PredictionRows design) beta one effects
            if change then
                designData[0] <- 9.
                curveData[0] <- 9.
                trials[0] <- 99
                effects[0] <- other
            do! observedDesign
            do! curve
            do! clumped
            do! rows
        }
    same (build (program false)) (build (program true))

[<Fact>]
let ``A scope takes an argument without a type for a prior and not for a dimension`` () =
    let declare (scope: ModelScope) name prior = scope.Parameter(name, prior)
    let model = Model()
    declare model.Root "x" (Normal(0., 1.)) |> ignore
    declare (model.Scope "part") "x" (HalfNormal 1.) |> ignore
    let blocks = model.Compile().Parameters |> Seq.map (fun p -> p.Name, p.Transform)
    Assert.Equal<(string * ParameterTransform) seq>(
        [ "x", ParameterTransform.Identity; "part.x", ParameterTransform.Log ],
        blocks
    )

[<Fact>]
let ``A model takes an argument without a type for a dimension`` () =
    let declare (model: Model) name size = model.Parameter(name, size)
    Assert.Equal(2, (declare (Model()) "sites" (Dimension("site", 2))).Length)

[<Fact>]
let ``Predictions for new groups match the core and keep a copy of the groups`` () =
    let groups = GroupIndex.Create(Series.Create([| "a"; "b"; "a" |], name = "school"), [| "a"; "b" |])
    let x = Series.Create([| -1.; 0.; 1. |], name = "x")
    let design = DesignMatrixBuilder().Intercept().Continuous(x).Build()
    let hits = Response.Binomial(ReadOnlySpan<int>([| 1; 2; 3 |]), 5)
    let scores = Response.Gaussian(ReadOnlySpan<float>([| 1.; 2.; 4. |]))
    let offset = Offset.Fixed(ReadOnlySpan<float>([| 0.5; 0.; 1. |]))
    let later = Offset.Fixed(ReadOnlySpan<float>([| 3.; 2.; 1. |]))
    let counts = RegressionSpec(design, hits, Link.Logit).WithVarying(groups, design, Covariance.Diagonal)
    let gaussian =
        RegressionSpec(design, scores, Link.Identity, offset).WithVarying(groups, design, Covariance.Diagonal)
    let spreads = GaussianGroupPrior.Diagonal(HalfNormal 1., HalfNormal 0.5)
    let sd = Expr.FromDouble 0.7
    let trials = [| 4; 5; 6 |]
    let mapped (effect: GroupEffect) = effect.ForPrediction(design, ReadOnlySpan<string>([| "new"; "a"; "new" |]))
    let actual =
        build (
            bayes {
                let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
                let! u = groupEffects "u" counts.Varying[0] spreads
                do! observeMixed "y" counts beta [| u |]
                let effects = [| mapped u |]
                let step = outcomeWithNewGroups "counts" counts (PredictionRows(design, trials = trials)) beta effects
                effects[0] <- u.ForPrediction(design, ReadOnlySpan<string>([| "a"; "a"; "a" |]))
                do! step
                let! v = groupEffects "v" gaussian.Varying[0] spreads
                do! observeGaussianMixed "z" gaussian beta sd [| v |]
                let rows = PredictionRows(design, offset = later)
                do! outcomeGaussianWithNewGroups "scores" gaussian rows beta sd [| mapped v |]
            }
        )

    let expected = Model()
    let beta = expected.Coefficients("beta", design.Schema, Normal(0., 1.))
    let u = expected.GroupEffects("u", counts.Varying[0], spreads)
    expected.Observe("y", counts, beta, ReadOnlySpan<GroupEffect>([| u |]))
    let first = [| mapped u |]
    expected.OutcomeWithNewGroups(
        "counts",
        counts,
        design,
        beta,
        ReadOnlySpan<PredictiveGroup>(first),
        trials = ReadOnlySpan<int>(trials)
    )
    let v = expected.GroupEffects("v", gaussian.Varying[0], spreads)
    expected.Observe("z", gaussian, beta, ReadOnlySpan<GroupEffect>([| v |]), sd)
    let second = [| mapped v |]
    expected.OutcomeWithNewGroups(
        "scores",
        gaussian,
        design,
        beta,
        ReadOnlySpan<PredictiveGroup>(second),
        offset = later,
        standardDeviation = sd
    )
    same expected actual
