// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.NormalProbabilityTests

open System
open Xunit
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

// The model of the guide Custom-models.md.
let private detection =
    bayes {
        let! d = parameter "d" (Normal(1., 1.))
        let! b = parameter "b" (Normal(0., 1.))
        do! observeSuccesses "hits" (Binomial(Functions.Phi(d / 2. - b))) (Response.Binomial([| 60 |], 100))
        do! observeSuccesses "falseAlarms" (Binomial(Functions.Phi(-d / 2. - b))) (Response.Binomial([| 11 |], 100))
    }
    |> build

[<Fact>]
let ``The signal detection example matches the integrated posterior`` () =
    // ReferenceValues/normal_probability.py gives the posterior means by numerical integration. The seed was fixed before
    // the first comparison.
    let options = NutsOptions(1431UL, Chains = 4, Warmup = 1000, Draws = 5000)
    let fit = detection.Sample(options, cancellationToken = TestContext.Current.CancellationToken)
    Assert.Equal(0, fit.Divergences)
    for name, expected in [ "d", 1.4666701767784263; "b", 0.48269898261186733 ] do
        let chains = fit[name].ByChain 0
        let draws = Array.concat chains
        let size = ChainDiagnostics.EffectiveSampleSize chains
        let error = Stats.StandardDeviation<float>(ReadOnlySpan<float> draws) / sqrt size
        Assert.True(size > 2000.)
        Assert.InRange((Stats.Mean<float>(ReadOnlySpan<float> draws) - expected) / error, -4., 4.)

[<Fact>]
let ``A reading at the limit of a sensor uses the logarithm of the upper tail`` () =
    let model =
        bayes {
            let! mean = freeParameter "mean"
            do! addLogDensity (2. * Functions.LogPhi((mean - 10.) / 2.))
        }
        |> build

    // At 10 − 80 each reading is 40 standard deviations below the limit. The issue gives the value and slope of LogPhi.
    let value, gradient = evaluate model [| -70. |]
    Assert.Equal(2. * -804.6084420137538, value, 1e-11)
    Assert.Equal(40.02496884720726, gradient[0], 1e-12)

[<Fact>]
let ``One success far in the tail has a finite log probability through a lookup and a complement`` () =
    let groups = GroupIndex.Create(Series.Create([| "a"; "b" |], name = "person"), levels = [| "a"; "b" |])
    let probabilities: (Expr -> Expr) list =
        [
            fun x -> Functions.Phi x[groups]
            fun x -> (Functions.Phi x)[groups]
            fun x -> 1. - Functions.Phi(-x)[groups]
        ]

    for probability in probabilities do
        let model = Model()
        let x = model.FreeParameter("x", Dimension.ForGroups groups)
        model.Observe("hits", Binomial(probability x), Response.Binomial([| 1; 1 |], 1))
        let value, gradient = evaluate model [| -40.; -10. |]
        Assert.Equal(-804.6084420137538 - 53.23128515051247, value, 1e-11)
        Assert.Equal(40.02496884720726, gradient[0], 1e-12)
        Assert.Equal(10.098093233962512, gradient[1], 1e-12)
