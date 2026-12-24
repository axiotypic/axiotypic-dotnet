// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp.Tests

open System
open Xunit

/// Each distribution from F#. SeriesFormula is opened last here, and first in the module below. A distribution with the
/// name of one of its functions compiles in one order only.
module DistributionTests =
    open Axiotypic.Bayesian
    open Axiotypic.Bayesian.FSharp
    open Axiotypic.Numerics
    open Axiotypic.Modeling
    open type Axiotypic.Modeling.Formulas.SeriesFormula

    let private data = [| 0.4; 1.3; 0.2; 2.2 |]
    let private number = Expr.FromDouble
    let private options = NutsOptions(11UL, Chains = 2, Warmup = 100, Draws = 50)

    // Builds the same model in C# style, then compares seeded draws and the terms of a score.
    let private check (program: Step<unit>) (direct: Model) =
        let actual, expected = build program, direct
        let fit, other = actual.Sample(options), expected.Sample(options)
        for variable in other.Variables do
            Assert.Equal<float>(variable.Draws(), fit[variable.Name].Draws())
        let score (model: Model) (draws: Posterior) = model.LogLikelihood(draws, "y").Loo().Elpd
        Assert.True(Double.IsFinite(score actual fit))
        Assert.Equal(score expected other, score actual fit)
        fit

    [<Fact>]
    let ``A Student t model with heavy-tailed priors matches C sharp and accepts an update`` () =
        let program =
            bayes {
                let! location = parameter "location" (StudentT(3., 0., 2.))
                let! scale = parameter "scale" (HalfCauchy 1.)
                let! spread = parameterOn "spread" (Dimension("site", 2)) (HalfStudentT(4., 0.5))
                do! observeValues "y" (StudentT(4., location, scale)) data
                do! observeValues "size" (HalfStudentT(number 4., spread)) [| 0.3; 0. |]
            }
        let direct = Model()
        let location = direct.Parameter("location", StudentT(3., 0., 2.))
        let scale = direct.Parameter("scale", HalfCauchy 1.)
        let spread = direct.Parameter("spread", HalfStudentT(4., 0.5), Dimension("site", 2))
        direct.Observe("y", StudentT(number 4., location, scale), ReadOnlySpan data)
        direct.Observe("size", HalfStudentT(number 4., spread), ReadOnlySpan [| 0.3; 0. |])
        let fit = check program direct
        let batch = fit.BeginUpdate()
        let shift = batch.Parameter("shift", StudentT(number 5., batch.Retain "location", batch.Retain "scale"))
        batch.Observe("next", HalfCauchy(batch.Fitted "scale"), ReadOnlySpan [| 0.7 |])
        batch.Observe("more", StudentT(number 4., shift, number 1.), ReadOnlySpan [| 0.1 |])
        Assert.Equal(100, batch.Update().["shift"].Draws().Length)

    [<Fact>]
    let ``A gamma model with an exponential prior matches C sharp and accepts an update`` () =
        let program =
            bayes {
                let! mean = parameter "mean" (Exponential 0.5)
                let! shape = parameter "shape" (Gamma(2., 1.))
                do! observeValues "y" (Gamma(shape, shape / mean)) data
                do! observeValues "wait" (Exponential mean) [| 0.3; 0. |]
            }
        let direct = Model()
        let mean = direct.Parameter("mean", Exponential 0.5)
        let shape = direct.Parameter("shape", Gamma(2., 1.))
        direct.Observe("y", Gamma(shape, shape / mean), ReadOnlySpan data)
        direct.Observe("wait", Exponential mean, ReadOnlySpan [| 0.3; 0. |])
        let fit = check program direct
        let batch = fit.BeginUpdate()
        let rate = batch.Parameter("rate", Gamma(batch.Retain "shape", number 2.))
        batch.Observe("next", Exponential rate, ReadOnlySpan [| 0.7 |])
        batch.Observe("more", Gamma(number 2., rate), ReadOnlySpan [| 0.1 |])
        Assert.Equal(100, batch.Update().["rate"].Draws().Length)

    [<Fact>]
    let ``A negative binomial model matches C sharp, accepts an update and compares with a Poisson model`` () =
        let x = Series.Create([| -1.; 0.; 1.; 2.; 0.; 1. |], name = "x")
        let events = Series.Create([| 0; 9; 1; 30; 2; 0 |], name = "events")
        let spec = Poisson(events).On(Intercept + Effect x)
        let counts = spec.Response :?> PoissonResponse
        let program =
            bayes {
                let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
                let! variation = parameter "variation" (HalfNormal 1.)
                let distribution = NegativeBinomial(spec.PredictMean beta, variation * variation)
                do! observeNegativeBinomial "y" distribution counts
                do! scope "part" (outcomeNegativeBinomial "next" (NegativeBinomial(4., variation)) 2)
            }
        let direct = Model()
        let beta = direct.Coefficients("beta", spec.Design.Schema, Normal(0., 1.))
        let variation = direct.Parameter("variation", HalfNormal 1.)
        direct.Observe("y", NegativeBinomial(spec.PredictMean beta, variation * variation), counts)
        let fit = check program direct
        let model = build program
        Assert.Equal(4., model.Predict(model.Sample options).["part.next"].Draws(1).[0])
        let batch = fit.BeginUpdate()
        let more = NegativeBinomial(number 3., batch.Retain "variation")
        batch.Observe("next", more, Response.Poisson(ReadOnlySpan [| 4; 0 |]))
        batch.Outcome("later", more, 2)
        let updated = batch.Update()
        Assert.Equal(3., batch.Predict(updated).["later"].Draws(1).[0])

        let poisson =
            build (
                bayes {
                    let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
                    do! observe "y" spec beta
                }
            )
        let score (model: Model) (draws: Posterior) = model.LogLikelihood(draws, "y").Loo()
        let comparison =
            ModelComparison.Compare(score poisson (poisson.Sample options), score direct (direct.Sample options))
        Assert.True(comparison.ElpdDifference > 0.)

/// The other order of opening the namespaces.
module DistributionNameTests =
    open type Axiotypic.Modeling.Formulas.SeriesFormula
    open Axiotypic.Modeling
    open Axiotypic.Numerics
    open Axiotypic.Bayesian.FSharp
    open Axiotypic.Bayesian

    [<Fact>]
    let ``The names compile when Bayesian is opened after the series formula`` () =
        let names (distributions: RealDistribution list) = [ for d in distributions -> d.GetType().Name ]
        Assert.Equal<string list>(
            [ "StudentT"; "HalfStudentT"; "HalfCauchy"; "Gamma"; "Exponential" ],
            names [ StudentT(3., 0., 1.); HalfStudentT(3., 1.); HalfCauchy 1.; Gamma(2., 1.); Exponential 1. ]
        )
        Assert.Equal("NegativeBinomial", NegativeBinomial(2., 1.).GetType().Name)
        Assert.NotNull(Intercept)
