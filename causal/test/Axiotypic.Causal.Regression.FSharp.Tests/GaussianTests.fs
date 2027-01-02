// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Regression.FSharp.Tests.GaussianTests

open System
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Regression
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``Tutoring changes the mean score by sixteen thirds of a point`` () =
    let builder = DagBuilder()
    let t = builder.AddObservedVariable "tutoring"
    let s = builder.AddObservedVariable "prior"
    let y = builder.AddObservedVariable "score"
    builder.AddArrow(s, t)
    builder.AddArrow(s, y)
    builder.AddArrow(t, y)
    let question = builder.Build().TotalEffect(t, y)
    let students = DataFrame()
    students.Add(Series.Create([| 0; 0; 0; 0; 0; 0; 0; 0; 1; 1; 1; 1 |], name = "prior"))
    students.Add(Series.Create([| 0; 0; 1; 1; 1; 1; 1; 1; 0; 0; 1; 1 |], name = "tutoring"))
    students.Add(Series.Create([| 38.; 42.; 46.; 54.; 48.; 52.; 49.; 51.; 67.; 73.; 64.; 68. |], name = "score"))
    let terms = Formula.Cross(Formula.Continuous<int>("tutoring"), Formula.Continuous<int>("prior"))
    let recipe = Formula.Gaussian("score").On(Formula.Intercept + terms)
    let plan = question.AdjustFor([| s |]).BindOutcome(recipe, students).RequirePlan()
    let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
    let result = comparison.FitGaussian()
    let change = result.Summary[2]
    let tolerance = 1e-10
    Assert.Same(comparison, result.Comparison)
    Assert.Equal(8, result.Fit.GetFitOrThrow().DegreesOfFreedom)
    Assert.Equal(50., result.Summary[0].Value, tolerance)
    Assert.Equal(166. / 3., result.Summary[1].Value, tolerance)
    Assert.Equal(EffectMeasure.MeanDifference, change.Measure)
    Assert.Equal(16. / 3., change.Value, tolerance)
    Assert.Equal(Math.Sqrt(209. / 54.), result.StandardError.Value, tolerance)
    Assert.Equal(EffectInterval.Confidence, change.Interval)
    Assert.Equal(Nullable 0.95, (nonNull change.Uncertainty).Level)
    Assert.Equal(0.7966721569958164, change.Lower.Value, tolerance)
    Assert.Equal(9.86999450967081, change.Upper.Value, tolerance)
    Assert.Contains("Mean difference", sprintf "%O" result, StringComparison.Ordinal)
