// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.CustomDistributionTests

open System
open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling

let private gaussian (mu: Expr) (sd: Expr) =
    CustomDistribution(
        "My normal",
        DistributionSupport.Real,
        [| mu; sd |],
        (fun x p ->
            let z = (x - p[0]) / p[1]
            -0.5 * z * z - Functions.Log(p[1]) - (0.5 * log (2. * Math.PI))),
        draw = (fun p rng -> Math.FusedMultiplyAdd(p[1], NormalDistribution.Standard.Sample(rng), p[0])),
        mean = mu
    )

[<Fact>]
let ``A caller's normal gives the same density, gradient, draws and LOO`` () =
    let make (normal: Expr -> Expr -> RealDistribution) =
        bayes {
            let! mu = parameter "mu" (normal (Expr.FromDouble 1.) (Expr.FromDouble 2.))
            let response = normal mu (Expr.FromDouble 0.75)
            do! scope "sensor" (observeValues "y" response [| 0.2; -0.3; 0.9 |])
            do! outcomeValues "next" response 2
        }
        |> build

    let check (model: Model) =
        let gradient = Array.zeroCreate<float> 1
        let value = model.Compile().Evaluate(ReadOnlySpan [| -0.2 |], Span gradient)
        let draws = model.SamplePrior(40, 81UL)
        let future = model.Simulate(draws, 82UL)
        let means = model.PredictExpectedResponse(draws)
        Assert.Equal<float>(draws["mu"].Draws(), means["next"].Draws(1))
        let fit = model.Sample(NutsOptions(83UL, Chains = 1, Warmup = 60, Draws = 80))
        let rows = model.LogLikelihood(fit, "sensor.y")
        let terms = Array.zeroCreate<float>(fit.Draws * 3)
        rows.AsTensorSpan().FlattenTo(Span terms)
        value, gradient[0], draws["mu"].Draws(), future["next"].Draws(1), fit["mu"].Draws(), terms, rows.Loo().Elpd

    let expected = make (fun mu sd -> Normal(mu, sd)) |> check
    let actual = make (fun mu sd -> gaussian mu sd) |> check
    Assert.True((expected = actual))

[<Fact>]
let ``The exponential example uses the generator on the original scale`` () =
    let waitingTime =
        let generator = ExponentialDistribution 1.
        CustomDistribution(
            "Waiting time",
            DistributionSupport.Positive,
            [||],
            (fun x _ -> -x),
            draw = (fun _ rng -> generator.Sample(rng)),
            mean = Expr.FromDouble 1.
        )
    let model =
        bayes {
            let! sd = parameter "sd" waitingTime
            do! observeValues "y" (Normal(0., sd)) [| 0.2; -0.3; 0.9 |]
        }
        |> build
    let prior = model.SamplePrior(20, 88UL)
    Assert.True(prior["sd"].Draws() |> Array.forall (fun x -> x > 0.))

[<Fact>]
let ``An observation without a draw function leaves prior draws available`` () =
    let model =
        bayes {
            let! a = parameter "a" (Normal(0., 1.))
            let unit = CustomDistribution("Unit density", DistributionSupport.Unit, [||], fun _ _ -> Expr.FromDouble 0.)
            do! observeValues "p" unit [| 0.5 |]
            do! observeLogLikelihoods "hit" (Functions.LogLogistic a) LikelihoodKind.Probability [| 1. |]
        }
        |> build
    let prior = model.SamplePrior(4, 84UL)
    let error = Assert.Throws<InvalidOperationException>(fun () -> model.Simulate(prior, 85UL) |> ignore)
    Assert.Contains("Unit density", error.Message)
    let fit = model.Sample(NutsOptions(86UL, Chains = 1, Warmup = 40, Draws = 40))
    Assert.Equal(LikelihoodKind.Probability, model.LogLikelihood(fit, "hit").Kind)

// Six successes in nine trials and three in five, with 84 and 10 ways to arrange them.
let private binomialTerms (p: Expr) =
    Expr.Constant [| log 84.; log 10. |]
    + Expr.Constant [| 6.; 3. |] * Functions.Log p
    + Expr.Constant [| 3.; 2. |] * Functions.Log(1. - p)

let private scores (observations: Expr -> Step<unit>) =
    let model =
        bayes {
            let! p = parameter "p" (Beta(2., 2.))
            do! scope "site" (observations p)
        }
        |> build
    let fit = model.Sample(NutsOptions(96UL, Chains = 1, Warmup = 60, Draws = 80))
    model, model.LogLikelihood(fit, "site.y")

let private binomial (trials: int array) =
    let counts = Response.Binomial(ReadOnlySpan<int>([| 6; 3 |]), ReadOnlySpan<int>(trials))
    scores (fun p -> observeSuccesses "y" (Binomial p) counts)

[<Fact>]
let ``Custom terms with trial counts compare with a binomial model`` () =
    let observed = [| 6.; 3. |]
    let trials = [| 9; 5 |]

    let model, rows =
        scores (fun p ->
            let step = observeLogLikelihoodsWithTrials "y" (binomialTerms p) LikelihoodKind.Probability observed trials
            // The step already holds copies, so these changes must not reach the model.
            observed[0] <- 0.
            trials[0] <- 20
            step)

    let reference, baseline = binomial [| 9; 5 |]
    let actual = Array.zeroCreate<float> 1
    let expected = Array.zeroCreate<float> 1
    let density = model.Compile().Evaluate(ReadOnlySpan [| 0.6 |], Span actual)
    Assert.Equal(reference.Compile().Evaluate(ReadOnlySpan [| 0.6 |], Span expected), density, 1e-12)
    Assert.Equal(expected[0], actual[0], 1e-12)

    // Check each score at its own draws, because rounding can make two fits with the same seed differ.
    let logChoose = [| log 84.; log 10. |]
    for score in [ baseline; rows ] do
        Assert.Equal(LikelihoodKind.Probability, score.Kind)
        Assert.Equal<int>([| 0; 1 |], score.Units)
        let p = score.Source["p"].Draws()
        for draw in 0 .. p.Length - 1 do
            for row, hits, misses in [ 0, 6., 3.; 1, 3., 2. ] do
                let term = logChoose[row] + hits * log p[draw] + misses * log (1. - p[draw])
                Assert.Equal(term, score.AsTensorSpan()[ReadOnlySpan [| 0n; nativeint draw; nativeint row |]], 1e-12)

    let comparison = ModelComparison.Compare(baseline.Loo(), rows.Loo())
    Assert.Equal(2, comparison.PointwiseDifferences.Count)

[<Fact>]
let ``A comparison refuses custom terms with other trial counts or none`` () =
    let _, baseline = binomial [| 10; 5 |]
    let kind = LikelihoodKind.Probability
    let _, other = scores (fun p -> observeLogLikelihoodsWithTrials "y" (binomialTerms p) kind [| 6.; 3. |] [| 9; 5 |])
    let _, none = scores (fun p -> observeLogLikelihoods "y" (binomialTerms p) kind [| 6.; 3. |])
    for rows in [ other; none ] do
        let error =
            Assert.Throws<ArgumentException>(fun () -> ModelComparison.Compare(baseline.Loo(), rows.Loo()) |> ignore)
        Assert.Contains("The trial counts differ.", error.Message)

[<Fact>]
let ``Invalid successes or trial counts are refused when the model is built`` () =
    let refuses name kind observed trials =
        let program =
            bayes {
                let! p = parameter "p" (Beta(2., 2.))
                do! observeLogLikelihoodsWithTrials "y" (binomialTerms p) kind observed trials
            }
        Assert.Throws<ArgumentException>(name, fun () -> build program |> ignore) |> ignore

    let probability = LikelihoodKind.Probability
    refuses "trials" probability [| 10.; 3. |] [| 9; 5 |]
    refuses "trials" probability [| -1.; 3. |] [| 9; 5 |]
    refuses "trials" probability [| 6.5; 3. |] [| 9; 5 |]
    refuses "trials" probability [| 6.; 3. |] [| 9 |]
    refuses "trials" probability [| 6.; 3. |] [||]
    refuses "trials" LikelihoodKind.Density [| 6.; 3. |] [| 9; 5 |]
    refuses "observed" probability [| nan; 3. |] [| 9; 5 |]
