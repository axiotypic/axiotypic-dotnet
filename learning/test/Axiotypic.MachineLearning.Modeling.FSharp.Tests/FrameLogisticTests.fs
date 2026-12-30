// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.FrameLogisticTests

open System
open Axiotypic.DataFrames
open Axiotypic.MachineLearning
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics
open Xunit

let private hours = Col.Named<float>("hours")
let private site = Col.Named<string>("site")
let private outcome = Col.Named<float>("outcome")

let private labels = [| 0.; 1.; 1.; 0. |]

let private visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 0.; 2.; nan; 2. |], "hours"),
        ReadOnlySeries.Create([| "A"; "B"; "A"; "B" |], "site"),
        ReadOnlySeries.Create(labels, "outcome")
    )

let private query =
    ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "C" |], "site"), ReadOnlySeries.Create([| nan |], "hours"))

[<Fact>]
let TheSameColumnsGiveTheSameScoresAsASeparateFit () =
    let features =
        Features.Combine(
            hours.ImputeMean().Standardize(),
            site.Trim().Treatment(reference = "A", unknownLevel = "Other")
        )

    let classifier = Classifiers.Logistic(1.)
    let plan = features.Then(classifier)
    let fit = plan.Fit(visits, target = outcome)
    let encoder = features.Fit(visits)
    let training = encoder.Transform(visits).AsTensorSpan()
    let separate = classifier.FitSpan(&training, ReadOnlySpan labels)
    let row = encoder.Transform(query).AsTensorSpan()
    let expected = Array.zeroCreate<float> 1
    let actual = Array.zeroCreate<float> 1

    separate.PredictLogOddsInto(&row, expected)
    Assert.Equal<float>(expected, fit.PredictLogOdds(query))
    fit.PredictLogOddsInto(query, Span actual)
    Assert.Equal<float>(expected, actual)

    separate.PredictProbabilitiesInto(&row, expected)
    Assert.Equal<float>(expected, fit.PredictProbabilities(query))
    fit.PredictProbabilitiesInto(query, Span actual)
    Assert.Equal<float>(expected, actual)
    Assert.Equal(0.516550, actual[0], 1e-6)

    separate.PredictLabelsInto(&row, expected)
    Assert.Equal<float>(expected, fit.PredictLabels(query))
    fit.PredictLabelsInto(query, Span actual)
    Assert.Equal<float>(expected, actual)
    Assert.Equal(1., actual[0])

[<Fact>]
let TheRuleAndUnknownSitePolicySurviveFitting () =
    let rule = LabelRule(positiveLabel = 0., negativeLabel = 1., threshold = 0.6, tieIsPositive = false)
    let features = Features.Combine(hours.ImputeMean(), site.Trim().Treatment("A"))
    let plan = features.Then(Classifiers.Logistic(1., labelRule = rule))
    let fit = plan.Fit(visits, outcome)
    Assert.Equal(rule, plan.LabelRule)
    Assert.Equal(rule, fit.LabelRule)
    let error = Assert.Throws<ArgumentException>(fun () -> fit.PredictLabels(query) |> ignore)
    Assert.Contains("site", error.Message)

    Assert.Throws<NotSupportedException>(fun () ->
        plan.Fit(visits, outcome, weights = Col.Named<float>("weights")) |> ignore)
    |> ignore
