// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Bayesian.FSharp.Tests.PosteriorShapTests

open System
open System.Numerics.Tensors
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.MachineLearning.Bayesian
open Axiotypic.MachineLearning.Explainability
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

[<Fact>]
let TheBlockNameAndTheTensorGiveTheSameExpectedSuccesses () =
    let reference =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| 8.; 10.; 12. |], name = "age"),
            ReadOnlySeries.Create([| 3; 5; 7 |], name = "hits")
        )

    let age = Formula.Continuous<float>("age", Center.Mean)
    let spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age).Bind(reference)
    let model = Model()
    let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 2.))
    model.Observe("hits", spec, beta)
    let token = TestContext.Current.CancellationToken
    let posterior = model.Sample(NutsOptions(42UL, Chains = 2, Warmup = 40, Draws = 5), cancellationToken = token)

    let source = posterior.Reweight((fun draw -> log (1. + float draw.Draw)), smooth = false, cancellationToken = token)

    let rows = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 9.; 11.; 12. |], name = "age"))
    let trials = [| 5; 20; 1 |]
    let progress = ShapProgress()

    let named =
        PosteriorShap.Exact(
            spec,
            source,
            coefficientBlockName = "beta",
            reference = reference,
            rows = rows,
            scale = PredictionScale.ExpectedSuccesses,
            trials = trials,
            limits = ShapLimits(Progress = progress),
            cancellationToken = token
        )

    // Ten draws fit in one group. Each query needs a batch for its reference mean and one for its prediction.
    Assert.Equal(ShapSnapshot(6L, Nullable 6L, 0L, Nullable 0L), progress.Read())

    let block = source["beta"]
    let shape = [| nativeint source.Chains; nativeint source.Draws; nativeint block.Length |]
    let draws = Tensor.CreateFromShape<float>(ReadOnlySpan shape)
    block.CopyDrawsTo(draws.AsTensorSpan())
    let weights = Tensor.Create(source.Weights(), ReadOnlySpan shape[..1])

    let supplied =
        PosteriorShap.ExactFromCoefficients(
            spec,
            coefficients = draws,
            reference = reference,
            rows = rows,
            scale = PredictionScale.ExpectedSuccesses,
            weights = weights,
            trials = trials,
            cancellationToken = token
        )

    for chain in 0 .. source.Chains - 1 do
        for draw in 0 .. source.Draws - 1 do
            // Raw weights 1 to 5 in each of two chains sum to 30.
            let pair = [| nativeint chain; nativeint draw |]
            Assert.Equal(float (draw + 1) / 30., supplied.Weights[ReadOnlySpan pair], 1e-14)
            Assert.Equal(named.Weights[ReadOnlySpan pair], supplied.Weights[ReadOnlySpan pair], 1e-14)
            let joint = source.GetDraw(chain, draw)

            for row in 0 .. trials.Length - 1 do
                let index = Array.append pair [| nativeint row |]
                let years = [| 9.; 11.; 12. |]
                let logOdds = joint["beta", 0] + joint["beta", 1] * (years[row] - 10.)
                let successes = float trials[row] / (1. + exp -logOdds)
                Assert.Equal(successes, named.Predictions[ReadOnlySpan index], 1e-12)
                Assert.Equal(named.Predictions[ReadOnlySpan index], supplied.Predictions[ReadOnlySpan index])
                let input = Array.append index [| 0n |]
                Assert.Equal(named.Values[ReadOnlySpan input], supplied.Values[ReadOnlySpan input])

[<Fact>]
let MagnitudesAreAveragedOverQueriesBeforeTheDrawsAreWeighted () =
    let rows = DataFrame()
    rows.Add(Series.Create([| 0.; 4. |], name = "x"))
    rows.Add(Series.Create([| 1.; 2. |], name = "y"))
    let x = Formula.Continuous<float>("x")
    let spec = Formula.Gaussian("y").On(Formula.Intercept + x).Bind(rows)
    // The slopes are 1 and -2. They give changes of -2 and +2, then +4 and -4.
    let beta = Tensor.Create([| 1.; 1.; 1.; -2. |], ReadOnlySpan [| 1n; 2n; 2n |])
    let weights = Tensor.Create([| 1.; 3. |], ReadOnlySpan [| 1n; 2n |])
    let result = PosteriorShap.ExactFromCoefficients(spec, beta, rows, rows, PredictionScale.Mean, weights)
    Assert.Equal(2.5, result.SummarizeContribution(0, 0).Mean)
    let size = result.SummarizeMeanAbsoluteContribution(0, level = 0.5)
    Assert.Equal(3.5, size.Mean)
    Assert.Equal(0.5, size.Level)
    Assert.Equal(2., size.Lower)
    Assert.Equal(4., size.Upper)
    let outside () = result.SummarizeMeanAbsoluteContribution 1 |> ignore
    Assert.Throws<ArgumentOutOfRangeException>("input", outside) |> ignore
