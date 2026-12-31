// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.ExtendedGlmTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

let private near (expected: float) (actual: float) = Assert.Equal(expected, actual, 1e-10 + 1e-8 * abs expected)

let private line (x: float array) = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan x).Build()

[<Fact>]
let ``a gamma and an exponential model have the mean of the group`` () =
    let design = DesignMatrixBuilder(4).Intercept().Build()
    let response = Response.Gaussian(ReadOnlySpan [| 1.; 2.; 4.; 5. |])
    let gamma = Glm.Fit(GlmSpec.Gamma(design, response, MeanLink.Log)).GetFitOrThrow()
    let exponential = Glm.Fit(GlmSpec.Exponential(design, response, MeanLink.Identity)).GetFitOrThrow()
    near (log 3.) gamma.Coefficients[0]
    near 3. exponential.Coefficients[0]

    // The squared relative residuals are 4/9, 1/9, 1/9 and 4/9.
    near (10. / 27.) gamma.Dispersion.Value
    near 1. exponential.Dispersion.Value
    near (-4. * (log 3. + 1.)) exponential.LogLikelihood.Value

[<Fact>]
let ``links and variance laws can be F# functions`` () =
    let design = line [| 0.; 1.; 2.; 3.; 4. |]
    let response = Response.Gaussian(ReadOnlySpan [| 2.1; 3.9; 9.5; 14.8; 41. |])
    let law = VarianceLaw.Custom("square", (fun mean -> mean * mean), lowestMean = 0.)
    let link = MeanLink.Custom("own log", log, exp, exp)
    let custom = Glm.Fit(GlmSpec.Quasi(design, response, link, law)).GetFitOrThrow()
    let gamma = Glm.Fit(GlmSpec.Gamma(design, response, MeanLink.Log)).GetFitOrThrow()
    near gamma.Coefficients[1] custom.Coefficients[1]
    near gamma.Dispersion.Value custom.Dispersion.Value
    Assert.False custom.LogLikelihood.HasValue
    Assert.True(Double.IsNaN custom.Deviance)
    near 2.075029200660 (exp gamma.Coefficients[1])

    let thrown = Assert.Throws<InvalidOperationException>(fun () -> custom.WithDispersion Dispersion.Deviance |> ignore)

    Assert.Contains("Pearson", thrown.Message, StringComparison.Ordinal)

[<Fact>]
let ``an estimated dispersion widens the errors of counts`` () =
    let groups = line [| 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |]
    let counts = Response.Poisson(ReadOnlySpan [| 12; 31; 18; 7; 25; 48; 19; 36 |])
    let visits = GlmSpec.Create(groups, counts, MeanLink.Log, VarianceLaw.Poisson)
    let fit = Glm.Fit(visits).GetFitOrThrow()
    let scaled = fit.WithDispersion Dispersion.Pearson
    let known = fit.WithDispersion(Dispersion.Fixed 1.)

    // The means of the groups are 17 and 32.
    let sum = Seq.sumBy (fun (y, mean) -> (y - mean) ** 2. / mean)
    let low = sum [ 12., 17.; 31., 17.; 18., 17.; 7., 17. ]
    let high = sum [ 25., 32.; 48., 32.; 19., 32.; 36., 32. ]
    near ((low + high) / 6.) scaled.Dispersion
    let ratio = scaled.GetCoefficientTest(1).StandardError / known.GetCoefficientTest(1).StandardError
    near (sqrt scaled.Dispersion) ratio
    Assert.Equal(Nullable 6, scaled.DegreesOfFreedom)
    Assert.False known.DegreesOfFreedom.HasValue
    Assert.Equal(DispersionWarnings.None, scaled.Warnings)

    let smaller = Glm.Fit(visits.Without(groups.Schema.Term "x")).GetFitOrThrow()
    let comparison = scaled.Compare smaller
    near ((smaller.Deviance - fit.Deviance) / scaled.Dispersion) comparison.Statistic
    Assert.Equal(
        struct (1, Nullable 6),
        struct (comparison.NumeratorDegreesOfFreedom, comparison.DenominatorDegreesOfFreedom)
    )

    // One observation for each coefficient leaves nothing to estimate the dispersion from.
    let full =
        Glm
            .Fit(
                GlmSpec.Create(
                    line [| 0.; 1. |],
                    Response.Poisson(ReadOnlySpan [| 3; 8 |]),
                    MeanLink.Log,
                    VarianceLaw.Poisson
                )
            )
            .GetFitOrThrow()

    Assert.Throws<InvalidOperationException>(fun () -> full.WithDispersion Dispersion.Pearson |> ignore) |> ignore

let private describe (set: ConfidenceSet) =
    match set.Kind with
    | ConfidenceSetKind.Interval -> $"from {set.Ranges[0].Lower:F2} to {set.Ranges[0].Upper:F2}"
    | ConfidenceSetKind.All -> "the data exclude no dose"
    | _ -> $"not an interval: {set}"

[<Fact>]
let ``the dose for a target has an interval if the slope is clear`` () =
    let doses = [| 0.5; 1.; 2.; 4.; 8. |]

    let fit (successes: int array) link =
        let responses = Response.Binomial(ReadOnlySpan successes, trials = 20)
        let spec = GlmSpec.Create(line (Array.map log doses), responses, link, VarianceLaw.Binomial)
        LinearEstimatePair.From(Glm.Fit(spec).GetFitOrThrow().WithDispersion(Dispersion.Fixed 1.))

    let clear = fit [| 1; 4; 9; 15; 19 |] MeanLink.Logit
    let half = MeanLink.Logit.GetPredictor 0.5
    let estimate = InverseResponse.Estimate(clear, half, DoseTransform.Log)
    near (exp (-clear.Intercept / clear.Slope)) estimate.Dose
    Assert.Equal(Nullable false, estimate.IsExtrapolated)
    let critical = clear.GetCriticalValue 0.95
    Assert.Equal("from 1.62 to 2.88", describe (InverseResponse.Fieller(clear, half, critical, DoseTransform.Log)))

    let delta scale = describe (InverseResponse.Delta(clear, half, critical, DoseTransform.Log, scale))
    Assert.Equal("from 1.65 to 2.81", delta DoseScale.Transformed)
    Assert.Equal("from 1.58 to 2.73", delta DoseScale.Original)

    // Here the response hardly changes with the dose.
    let weak = fit [| 7; 6; 9; 8; 10 |] MeanLink.Probit
    let most = MeanLink.Probit.GetPredictor 0.8
    let set = InverseResponse.Fieller(weak, most, critical, DoseTransform.Log)
    Assert.Equal(ConfidenceSetKind.TwoHalfLines, set.Kind)
    Assert.Equal(struct (0., infinity), struct (set.Ranges[0].Lower, set.Ranges[1].Upper))
    Assert.StartsWith("not an interval: (0, ", describe set, StringComparison.Ordinal)

[<Fact>]
let ``a dose transform can be made of F# functions`` () =
    let log10Dose = DoseTransform.Custom("log10", log10, (fun w -> 10. ** w), (fun w -> log 10. * 10. ** w))
    let line = LinearEstimatePair(-2., 1., 0.01, 0., 0.)
    let set = InverseResponse.Fieller(line, 0., 2., log10Dose)
    near (10. ** 1.8) set.Ranges[0].Lower
    near (10. ** 2.2) set.Ranges[0].Upper
    near (0.1 * log 10. * 100.) (InverseResponse.Estimate(line, 0., log10Dose).StandardError)

    Assert.Throws<ArgumentException>("covariance", (fun () -> LinearEstimatePair(1., 1., 1., 2., 1.) |> ignore))
    |> ignore
