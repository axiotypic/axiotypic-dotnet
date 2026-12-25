// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The same shared Gaussian test as Gaussian.Tests, with the model written as a computation expression. The project
// references only Axiotypic.Bayesian.FSharp, so the core, Modeling, Numerics and FSharp.Core all come through it.

open System
open System.Globalization
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Axiotypic.Modeling
open Axiotypic.Numerics
open type Axiotypic.Modeling.Formulas.SeriesFormula

// Every exact value is a fraction or a short sum near 1, so this absolute tolerance allows for rounding only.
let tolerance = 1e-12

// bayesian/eng/README.md explains how these limits were chosen before the first run. If a check fails, look for the
// cause. Another seed would hide it.
let standardErrors = 4.
let leastEffectiveSampleSize = 8000.
let largestRHat = 1.01
let samplingSeed = 20261225UL
let simulationSeed = 20261226UL

let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)

// The comparison is false for NaN, so NaN fails too.
let near label name expected actual =
    if not (abs (actual - expected) <= tolerance) then
        failwith (label + ": expected the " + name + " to be " + text expected + ", found " + text actual + ".")

    Console.WriteLine(label + ", " + name + ": " + actual.ToString("F6", CultureInfo.InvariantCulture))

let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create([| 1.; 4.; 4. |], name = "y")
let future = DataFrame()
future.Add(Series.Create([| 2. |], name = "x"))

let standard = Normal(0., 1.)

let program (spec: RegressionSpec) =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema standard
        do! observeGaussian "y" spec beta (Expr.FromDouble 1.)
        let! _ = deterministic "mean" (spec.PredictMean(spec.Design.Schema.Transform future, beta))
        return ()
    }

let evaluate (target: CompiledModel) (position: float array) =
    let gradient = Array.zeroCreate<float> target.CoordinateCount
    let density = target.Evaluate(ReadOnlySpan<float> position, Span<float> gradient)
    density, gradient

let checkDensity label (spec: RegressionSpec) =
    let near = near label
    let target = (build (program spec)).Compile()

    // The log density of a normal posterior with precision P and mean m has the gradient -P (b - m). So three gradients
    // give both without any sampling.
    let origin = snd (evaluate target [| 0.; 0. |])
    let first = Array.map2 (-) origin (snd (evaluate target [| 1.; 0. |]))
    let second = Array.map2 (-) origin (snd (evaluate target [| 0.; 1. |]))
    let determinant = first[0] * second[1] - second[0] * first[1]
    near "posterior mean of the intercept" (9. / 4.) ((second[1] * origin[0] - second[0] * origin[1]) / determinant)
    near "posterior mean of the slope" 1. ((first[0] * origin[1] - first[1] * origin[0]) / determinant)
    near "posterior variance of the intercept" (1. / 4.) (second[1] / determinant)
    near "posterior variance of the slope" (1. / 3.) (first[0] / determinant)
    near "posterior covariance" 0. ((0. - second[0]) / determinant)
    near "posterior covariance, transposed" 0. ((0. - first[1]) / determinant)

    // At the coefficients 1 and 2 the squared residuals add up to 14 and the squared coefficients to 5. The density
    // has five normal factors, and each has the constant log(2 pi) / 2.
    let density, gradient = evaluate target [| 1.; 2. |]
    near "log density" ((-19. - 5. * log (2. * Math.PI)) / 2.) density
    near "derivative for the intercept" 5. gradient[0]
    near "derivative for the slope" -3. gradient[1]

    // A model whose log density is the prior plus the prediction at 2. The prior is -(5 / 2) - log(2 pi) there, and has
    // the gradient [-1, -2].
    let probe = Model()
    let beta = (Step.toFunc (coefficients "beta" spec.Design.Schema standard)).Invoke probe.Root
    probe.AddLogDensity(spec.PredictMean(spec.Design.Schema.Transform future, beta))
    let density, gradient = evaluate (probe.Compile()) [| 1.; 2. |]
    near "prediction at 2 for the coefficients 1 and 2" 5. (density + 2.5 + log (2. * Math.PI))
    near "derivative of the prediction for the intercept" 1. (gradient[0] + 1.)
    near "derivative of the prediction for the slope" 2. (gradient[1] + 2.)

/// Checks an average over all draws. The bound uses the exact standard deviation and the least effective sample size, so
/// it does not depend on the draws.
let average name expected standardDeviation (chains: float array array) =
    let rHat = ChainDiagnostics.SplitRHat chains
    let size = ChainDiagnostics.EffectiveSampleSize chains

    if not (rHat <= largestRHat && size >= leastEffectiveSampleSize) then
        failwith ("draws: the " + name + " has an R-hat of " + text rHat + " and " + text size + " effective draws.")

    let bound = standardErrors * standardDeviation / sqrt leastEffectiveSampleSize
    let actual = chains |> Array.averageBy Array.average

    if not (abs (actual - expected) <= bound) then
        let limits = text bound + " of " + text expected
        failwith ("draws: expected the " + name + " to be within " + limits + ", found " + text actual + ".")

    let limits =
        bound.ToString("F4", CultureInfo.InvariantCulture)
        + " of "
        + expected.ToString("F4", CultureInfo.InvariantCulture)

    Console.WriteLine("draws, " + name + ": within " + limits)

/// Checks the mean and the variance of draws that should be normal. The square of a normal deviation has the standard
/// deviation sqrt(2) times the variance.
let moments name mean variance (chains: float array array) =
    average ("mean of the " + name) mean (sqrt variance) chains

    chains
    |> Array.map (Array.map (fun value -> (value - mean) * (value - mean)))
    |> average ("variance of the " + name) variance (sqrt 2. * variance)

let checkDraws spec =
    let model = build (program spec)
    // Print the seeds first, so that they also show if the library itself throws.
    let sampling = samplingSeed.ToString CultureInfo.InvariantCulture
    let simulation = simulationSeed.ToString CultureInfo.InvariantCulture
    Console.WriteLine("draws, seeds: " + sampling + " for the sampler and " + simulation + " for the simulation")

    let fit = model.Sample(NutsOptions(samplingSeed, Chains = 4, Warmup = 1000, Draws = 20000))

    if fit.Divergences <> 0 || fit.MaximumDepthHits <> 0 then
        let divergences = fit.Divergences.ToString CultureInfo.InvariantCulture
        let hits = fit.MaximumDepthHits.ToString CultureInfo.InvariantCulture
        failwith ("sampler: found " + divergences + " divergences and " + hits + " trajectories at the depth limit.")

    let byChain (variable: PosteriorVariable) element = variable.ByChain element |> Array.ofSeq
    let intercept = byChain fit["beta"] 0
    let slope = byChain fit["beta"] 1
    let mean = byChain fit["mean"] 0

    // The recorded mean must use the two coefficients of its own draw.
    for chain in 0 .. fit.Chains - 1 do
        for draw in 0 .. fit.Draws - 1 do
            let expected = intercept[chain][draw] + 2. * slope[chain][draw]

            if not (abs (mean[chain][draw] - expected) <= tolerance) then
                let found = text expected + ", found " + text (mean[chain][draw])
                failwith ("draws: expected a mean at 2 to be " + found + ".")

    // An update declares the new observation, because a computation expression cannot.
    let next = fit.BeginUpdate()
    next.Outcome("future", Normal(next.Fitted "mean", Expr.FromDouble 1.), 1)
    let observation = byChain (next.Simulate(fit, simulationSeed)["future"]) 0

    moments "intercept" (9. / 4.) (1. / 4.) intercept
    moments "slope" 1. (1. / 3.) slope

    // The product of two independent normal deviations has a variance equal to the product of their variances.
    (intercept, slope)
    ||> Array.map2 (Array.map2 (fun u v -> (u - 9. / 4.) * (v - 1.)))
    |> average "covariance of intercept and slope" 0. (sqrt (1. / 12.))

    moments "mean at 2" (17. / 4.) (19. / 12.) mean
    moments "new observation at 2" (17. / 4.) (31. / 12.) observation

    // Each observation must belong to the draw with the same indices. Observations from other draws have the same mean
    // and variance, but lie further from the mean of this draw.
    (observation, mean)
    ||> Array.map2 (Array.map2 (fun u v -> (u - v) * (u - v)))
    |> average "variance of the new observation about the mean of its draw" 1. (sqrt 2.)

let design = DesignMatrixBuilder().Intercept().Continuous(x).Build()
let built = RegressionSpec(design, Response.Gaussian(y), Link.Identity)
checkDensity "builder" built
checkDensity "series formula" (Gaussian(y).On(Intercept + Effect x, Link.Identity))
checkDraws built
