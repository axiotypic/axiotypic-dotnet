// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Regression.FSharp.Tests.NamespaceTests

open System
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Regression
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

// GlmResult is the Causal name. Glm, GlmSpec and ExtendedGlmResult are the Statistics names.
let private fitEffect (comparison: OutcomeComparison) : GlmResult = comparison.FitGlm()
let private fitWeighted (spec: GlmSpec) : ExtendedGlmResult = Glm.Fit spec

[<Fact>]
let ``both namespaces work in one file without qualified names`` () =
    let builder = DagBuilder()
    let t = builder.AddObservedVariable "t"
    let s = builder.AddObservedVariable "s"
    let y = builder.AddObservedVariable "y"
    builder.AddArrow(s, t)
    builder.AddArrow(s, y)
    builder.AddArrow(t, y)
    let question = builder.Build().TotalEffect(t, y)
    let treated = [| 0; 0; 1; 1; 0; 0; 1; 1 |]
    let strata = [| 0; 0; 0; 0; 1; 1; 1; 1 |]
    let outcome = [| 0; 1; 0; 1; 0; 1; 0; 1 |]
    let copies = [| 3; 1; 2; 2; 2; 2; 1; 4 |]
    let repeatRows (values: int array) = Array.collect id (Array.map2 Array.replicate copies values)
    let people = DataFrame()
    people.Add(Series.Create(repeatRows treated, name = "t"))
    people.Add(Series.Create(repeatRows strata, name = "s"))
    people.Add(Series.Create(repeatRows outcome, name = "y"))

    let recipe =
        Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int> "t" + Formula.Continuous<int> "s")

    let plan = question.AdjustFor([| s |]).BindOutcome(recipe, people).RequirePlan()
    let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
    let expected = (fitEffect comparison).Fit.GetFitOrThrow()

    let design =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous<int>("t", ReadOnlySpan treated)
            .Continuous<int>("s", ReadOnlySpan strata)
            .Build()

    let response = Response.Bernoulli(ReadOnlySpan outcome)
    let weights = ObservationWeights.Frequency(ReadOnlySpan copies)

    let fit =
        (fitWeighted (GlmSpec.Create(design, response, MeanLink.Logit, VarianceLaw.Binomial, weights = weights)))
            .GetFitOrThrow()

    Assert.Equal(int64 expected.ObservationCount, fit.ObservationCount)

    for j in 0..2 do
        Assert.Equal(expected.Coefficients[j], fit.Coefficients[j], 1e-9)
