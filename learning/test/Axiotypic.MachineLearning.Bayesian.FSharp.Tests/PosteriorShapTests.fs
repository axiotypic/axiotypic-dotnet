// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Bayesian.FSharp.Tests.PosteriorShapTests

open System
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.MachineLearning.Bayesian
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

[<Fact>]
let AgeAndGroupExplainTheProbabilityAtEachJointDraw () =
    let reference = DataFrame()
    reference.Add(Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"))
    reference.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
    reference.Add(Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits"))
    let age = Formula.Continuous<float>("age", Center.Mean)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference)
    let model = Model()
    let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 2.))
    model.Observe("hits", spec, beta)
    let posterior = model.Sample(NutsOptions(42UL, Chains = 2, Warmup = 40, Draws = 7))

    let query = DataFrame()
    query.Add(Series.Create([| "B" |], name = "group"))
    query.Add(Series.Create([| 12. |], name = "age"))
    let result = PosteriorShap.Exact(spec, posterior, "beta", reference, query, PredictionScale.Probability)
    Assert.Contains("95% credible interval", result.ToString(), StringComparison.Ordinal)
    Assert.Equal(TextContentWriter.Render(result), result.ToString())
    Assert.Equal("age", result.InputNames[0])
    Assert.Equal("group", result.InputNames[1])

    let count = posterior.Chains * posterior.Draws
    let starts = Array.zeroCreate count
    let predictions = Array.zeroCreate count
    let values = Array.zeroCreate (2 * count)
    result.BaseValues.FlattenTo(Span starts)
    result.Predictions.FlattenTo(Span predictions)
    result.Values.FlattenTo(Span values)

    for i in 0 .. count - 1 do
        Assert.Equal(predictions[i], starts[i] + values[2 * i] + values[2 * i + 1], 1e-13)

    let change = result.SummarizeContribution(0, 0, 0.9)
    Assert.Equal(0.9, change.Level)
    Assert.Equal(SummaryInterval.Central, change.IntervalKind)
    Assert.Equal(QuantileMethod.InvertedCdf, change.QuantileMethod)

    let ageMean = result.SummarizeContribution(0, 0, 0.95).Mean
    let groupMean = result.SummarizeContribution(0, 1, 0.95).Mean
    let total = result.SummarizeBaseValue(0).Mean + ageMean + groupMean
    Assert.Equal(result.SummarizePrediction(0).Mean, total, 1e-13)
