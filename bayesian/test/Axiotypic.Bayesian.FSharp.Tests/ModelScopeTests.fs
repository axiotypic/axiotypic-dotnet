// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.ModelScopeTests

open System
open Xunit
open Axiotypic.Numerics.GaussianProcesses
open Axiotypic.Modeling
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp

let private evaluate (model: Model) (point: float array) =
    let graph = model.Compile()
    let gradient = Array.zeroCreate<float> graph.CoordinateCount
    graph.Evaluate(ReadOnlySpan<float>(point), Span<float>(gradient)), gradient

[<Fact>]
let ``A scoped custom density fits and predicts without changing the target`` () =
    let station predict =
        bayes {
            let! mu = freeParameter "mu"
            do! addLogDensity (-0.5 * mu * mu)
            let sd = Expr.FromDouble 1.
            let reading = Normal(mu, sd)
            do! observeValues "y" reading [| 1. |]
            if predict then do! outcomeValues "next" reading 1
        }
    let pair predict =
        build (
            bayes {
                do! scope "left" (station predict)
                do! scope "right" (station predict)
            }
        )
    let model = pair true
    let point = [| 0.25; -0.5 |]
    Assert.Equal<float * float array>(evaluate (pair false) point, evaluate model point)
    let _, gradient = evaluate model point
    Assert.Equal<float>([| 0.5; 2. |], gradient)
    let fit = model.Sample(NutsOptions(11UL, Chains = 1, Warmup = 50, Draws = 50))
    let means = model.PredictExpectedResponse(fit)
    let simulated = model.Simulate(fit, 12UL)
    for prefix in [ "left"; "right" ] do
        Assert.Equal<float>(fit[prefix + ".mu"].Draws(), means[prefix + ".next"].Draws())
        Assert.All(simulated[prefix + ".next"].Draws(), (fun x -> Assert.True(Double.IsFinite(x))))

[<Fact>]
let ``A vector with a custom log factor belongs to the component`` () =
    let part =
        bayes {
            let! x = freeParameterOn "x" (Dimension("site", 2))
            do! addLogDensity (-0.5 * Functions.Sum(x * x))
        }
    let model = build (scope "part" part)
    Assert.Equal("part.x", model.Compile().Parameters[0].Name)
    let density, gradient = evaluate model [| 2.; -1. |]
    Assert.Equal(-2.5, density)
    Assert.Equal<float>([| -2.; 1. |], gradient)

[<Fact>]
let ``Prediction steps copy trial counts before the build`` () =
    let trials = [| 5; 0 |]
    let chance = Expr.FromDouble 0.5
    let rate = Expr.FromDouble 2.
    let future = outcomeSuccesses "hits" (Binomial chance) trials
    Array.Clear trials
    let design = DesignMatrixBuilder(2).Intercept().Build()
    let spec = RegressionSpec(design, Response.Binomial([| 2; 3 |], 5), Link.Logit)
    let part =
        bayes {
            let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
            do! future
            do! outcomeCounts "visits" (Poisson rate) 2
            let totals = [| 8; 12 |]
            let options = { OutcomeOptions.Default with Trials = totals }
            let step = outcome "next" spec design beta options
            Array.Clear totals
            do! step
        }
    let model = build (scope "site" part)
    let draws = model.SamplePrior(5, 1UL)
    let means = model.PredictExpectedResponse(draws)
    Assert.All(means["site.hits"].Draws(0), (fun x -> Assert.Equal(2.5, x)))
    Assert.All(means["site.hits"].Draws(1), (fun x -> Assert.Equal(0., x)))
    let simulated = model.Simulate(draws, 2UL)
    Assert.All(simulated["site.hits"].Draws(1), (fun x -> Assert.Equal(0., x)))
    Assert.All(means["site.visits"].Draws(1), (fun x -> Assert.Equal(2., x)))
    for beta, count in Seq.zip (draws["site.beta"].Draws()) (means["site.next"].Draws(1)) do
        Assert.Equal(12. / (1. + exp (-beta)), count, 1e-12)

[<Fact>]
let ``Exact curve steps copy the data and pass through the kernel settings`` () =
    let one = Expr.FromDouble 1.
    let points = [| 0.; 1. |]
    let values = [| 0.5; 1.5 |]
    let kernel = GaussianProcessKernel.Matern32
    let latent = gaussianProcessWith "f" points one one kernel 1e-6
    let joint = observeGaussianProcessWith "y" points values one one one (Some one) kernel 1e-6
    Array.Clear points
    Array.Clear values
    let part =
        bayes {
            let! f = latent
            do! outcomeValues "next" (Normal(f.Values, one)) 2
            do! joint
        }
    let model = build (scope "site" part)
    let direct = Model()
    let x = [| 0.; 1. |]
    let curve = direct.GaussianProcess("site.f", x, one, one, kernel, 1e-6)
    direct.Outcome("site.next", Normal(curve.Values, one), 2)
    direct.ObserveGaussianProcess("site.y", x, [| 0.5; 1.5 |], one, one, one, one, kernel, 1e-6)
    let point = [| -0.25; 0.5 |]
    Assert.Equal<float * float array>(evaluate direct point, evaluate model point)
    let draws = model.SamplePrior(5, 3UL)
    let reference = direct.SamplePrior(5, 3UL)
    Assert.Equal<float>(reference["site.f"].Draws(1), draws["site.f"].Draws(1))
    let means = model.PredictExpectedResponse(draws)
    Assert.Equal<float>(draws["site.f"].Draws(1), means["site.next"].Draws(1))
    Assert.All(means["site.y"].Draws(), (fun x -> Assert.Equal(1., x)))
