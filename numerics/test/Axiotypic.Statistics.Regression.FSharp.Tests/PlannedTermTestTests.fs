// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Plans a test of one term of a regression from F#. The C# tests check the numbers in more detail.
module Axiotypic.Statistics.Regression.FSharp.Tests.PlannedTermTestTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let private scores = [| 40.; 50.; 60.; 40.; 50.; 60.; 40.; 50.; 60. |]
let private lessons = [| 1.; 1.; 1.; 0.; 0.; 0.; 0.; 0.; 0. |]
let private earlier = Series.Create(scores, name = "earlier")
let private lesson = Series.Create(lessons, name = "lesson")

[<Fact>]
let ``a planned test of a term gives the power and the number of copies`` () =
    let means = Array.map2 (fun score lesson -> 20. + 0.6 * score + 5. * lesson) scores lessons
    let plan = Gaussian(Series.Create(means, name = "score")).On(Intercept + Effect earlier + Effect lesson)
    let test = PlannedTermTest.Create(plan, plan.Design.Schema.Term "lesson", standardDeviation = 8.)

    // The values come from exact fractions and mpmath 1.4.1.
    Assert.Equal(0.4885575271527071, test.GetPower 5, 1e-13)
    let found = test.FindSize 0.8
    Assert.Equal(Nullable 11, found.Size)
    Assert.Equal(0.82692966894592669, found.Probability, 1e-13)

    let limited = test.FindSize(0.8, largestSize = 10)
    Assert.Equal(PlannedSizeStatus.LargestSizeTooSmall, limited.Status)

    let small = test.GetResult()
    Assert.Equal(9L, small.RowCount)
    Assert.InRange(small.WrongSignRate, 0.001, 0.2)
    Assert.True(small.Exaggeration > 1.)

[<Fact>]
let ``the expected means can come from coefficients`` () =
    let rows =
        Gaussian(Series.Create(Array.zeroCreate<float> 9, name = "score"))
            .On(Intercept + Effect earlier + Effect lesson)
    let coefficients = rows.Design.Schema.BindCoefficients(ReadOnlySpan [| 20.; 0.6; 5. |])
    let plan = rows.WithResponse(Response.Gaussian(ReadOnlySpan(rows.PredictMean coefficients)))
    let test = PlannedTermTest.Create(plan, plan.Design.Schema.Term "lesson", 8., level = 0.01)
    Assert.Equal(0.01, test.Level)
    Assert.True(test.GetPower 5 < 0.4885)

[<Fact>]
let ``a noncentral F distribution gives the power of a test of several coefficients`` () =
    let critical = FDistribution(3., 176.).UpperQuantile 0.05
    let distribution = NoncentralFDistribution(3., 176., noncentrality = 11.25)
    Assert.Equal(0.80398691286517571, distribution.UpperProbability critical, 1e-13)
