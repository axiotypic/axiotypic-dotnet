// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.MixedQuadratureTests

open System
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Numerics.Integration
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let ``yes or no answers of small groups accept a quadrature order`` () =
    let answers = [| 1; 1; 1; 0; 0; 0; 1; 1; 0; 0; 1; 1; 0; 1; 0; 0 |]
    let people = Array.init 16 (fun row -> row / 2)
    let ones = DesignMatrixBuilder(16).Intercept().Build()
    let person = GroupIndex.Create(Series.Create(people, name = "person"), Array.init 8 id)

    let spec = RegressionSpec(ones, Response.Binomial(ReadOnlySpan answers, 1), Link.Logit).WithVarying(person, ones)

    let fit =
        GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.AdaptiveQuadrature, quadratureOrder = 60).GetFitOrThrow()

    Assert.Equal(60, fit.QuadratureOrder)

    // Integrate the probability of each pair of answers over the people with the estimates of the fit.
    let intercept = fit.Coefficients[0]
    let deviation = sqrt fit.Varying[0].Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]]

    let pair first second =
        let probability answer x = 1.0 / (1.0 + exp (if answer = 1 then -x else x))

        Integrate.GaussHermite(
            Func<float, float>(fun x -> probability first x * probability second x),
            intercept,
            deviation,
            order = 200
        )

    let expected = Seq.init 8 (fun i -> log (pair answers[2 * i] answers[2 * i + 1])) |> Seq.sum
    Assert.Equal(expected, fit.LogLikelihood, 1e-6)

[<Fact>]
let ``a caller can choose the formula of the standard errors`` () =
    // The example of the package's guide. Its C# test compares the values with lme4.
    let people = [| 1..25 |]
    let hard = Array.append (Array.create 14 0) (Array.create 11 1)
    let easy = Array.concat [ Array.create 5 0; Array.create 9 1; Array.create 2 0; Array.create 9 1 ]
    let answer = Series.Create(Array.append hard easy, name = "answer")
    let isEasy = Series.Create(Array.append (Array.create 25 0.) (Array.create 25 1.), name = "easy")
    let who = Series.Create(Array.append people people, name = "person", categories = CategorySet<int>(people))
    let answers = Bernoulli(answer).On(Intercept + Effect isEasy + Varying(Intercept, who))
    let easyError (fit: MixedModelFit) = sqrt fit.Covariance[ReadOnlySpan<nativeint> [| 1n; 1n |]]

    let options = MixedFitOptions(Method = MixedModelMethod.AdaptiveQuadrature)
    let usual = GeneralizedLinearMixedModel.Fit(answers, options).GetFitOrThrow()

    let faster =
        MixedFitOptions(
            Method = MixedModelMethod.AdaptiveQuadrature,
            CovarianceMethod = MixedCovarianceMethod.KnownVariances
        )

    let known = GeneralizedLinearMixedModel.Fit(answers, faster).GetFitOrThrow()

    Assert.Equal(MixedCovarianceMethod.Curvature, usual.CovarianceMethod)
    Assert.Equal(MixedCovarianceMethod.KnownVariances, known.CovarianceMethod)
    Assert.Equal(known.Coefficients[0], usual.Coefficients[0])
    Assert.Equal(0.78174, easyError usual, 1e-5)
    Assert.Equal(0.64337, easyError known, 1e-5)

[<Fact>]
let ``a group has an error for its deviation`` () =
    // The example of the package's guide, with a fifth school that has no pupils. The variances are 19/3 and 1.
    let score = Series.Create([| 0.; 1.; 2.; 2.; 3.; 4.; 4.; 5.; 6.; 6.; 7.; 8. |], name = "score")
    let ids = Array.init 12 (fun i -> 1 + i / 3)
    let school = Series.Create(ids, name = "school", categories = CategorySet<int>([| 1..5 |]))
    let spec = Gaussian(score).On(Intercept + Varying(Intercept, school))
    let fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow()
    let schools = fit.Varying[0]
    Assert.Equal(-2.85, schools.Modes[ReadOnlySpan<nativeint> [| 0n; 0n |]], 1e-6)
    Assert.Equal(sqrt (19.0 / 60.0), schools.ModeErrors[ReadOnlySpan<nativeint> [| 0n; 0n |]], 1e-6)
    Assert.Equal(sqrt (19.0 / 3.0), schools.ModeErrors[ReadOnlySpan<nativeint> [| 4n; 0n |]], 1e-6)

[<Fact>]
let ``a caller can search from several starting points`` () =
    // The example of the package's guide. Its C# test calculates the higher log likelihood from the covariance of the rows.
    let correct = Series.Create([| 18; 19; 17; 17; 3; 2; 3; 10 |], name = "correct")
    let hours = Series.Create([| 14.; 10.; 10.; 12.; 4.; 0.; 6.; 3. |], name = "hours")
    let schools = [| 1..4 |]
    let school = Series.Create([| 1; 1; 2; 2; 3; 3; 4; 4 |], name = "school", categories = CategorySet<int>(schools))
    let scores = Binomial(correct, 20).On(Intercept + Effect hours + Varying(Intercept, school))

    let usual = GeneralizedLinearMixedModel.Fit(scores).GetFitOrThrow()
    let options = MixedFitOptions(UseSeveralStarts = true)
    let wider = GeneralizedLinearMixedModel.Fit(scores, options).GetFitOrThrow()
    Assert.InRange(usual.LogLikelihood, -23.0, -22.0)
    Assert.Equal(-21.7174, wider.LogLikelihood, 1e-3)
    Assert.Equal(-0.0373, wider.Coefficients[1], 1e-3)

[<Fact>]
let ``a fit says if the people separate the answers`` () =
    // The example of the package's guide. Two more people with both answers prevent the separation.
    let fit (correct: int array) =
        let isRight = correct |> Array.collect (fun n -> Array.init 4 (fun question -> if question < n then 1 else 0))
        let ids = Array.init isRight.Length (fun row -> 1 + row / 4)
        let person = Series.Create(ids, name = "person", categories = CategorySet<int>([| 1 .. correct.Length |]))
        let answers = Bernoulli(Series.Create(isRight, name = "right")).On(Intercept + Varying(Intercept, person))
        GeneralizedLinearMixedModel.Fit(answers).GetFitOrThrow()

    let people = [| 4; 4; 4; 4; 0; 0; 0; 0; 0; 0 |]
    Assert.True((fit people).IsSeparated)
    Assert.False((fit (Array.append people [| 2; 1 |])).IsSeparated)

[<Fact>]
let ``a Laplace fit says if its standard deviation is too large`` () =
    // The example of the package's guide.
    let score = Series.Create([| 4; 4; 4; 4; 0; 0; 0; 0; 0; 0; 2; 1 |], name = "score")
    let takers = [| 1..12 |]
    let taker = Series.Create(takers, name = "taker", categories = CategorySet<int>(takers))
    let exam = Binomial(score, 4).On(Intercept + Varying(Intercept, taker))
    let quick = GeneralizedLinearMixedModel.Fit(exam).GetFitOrThrow()
    Assert.True((quick.IsVariationOverestimated = Nullable true))
