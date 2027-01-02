// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Regression.FSharp.Tests.TutoringTests

open System
open System.Threading
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Regression
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``Tutoring changes the standardized probability by fifteen percentage points`` () =
    let builder = DagBuilder()
    let t = builder.AddObservedVariable "tutoring"
    let s = builder.AddObservedVariable "prior"
    let y = builder.AddObservedVariable "passed"
    builder.AddArrow(s, t)
    builder.AddArrow(s, y)
    builder.AddArrow(t, y)
    let question = builder.Build().TotalEffect(t, y)

    let cell prior tutoring passes count = Array.init count (fun i -> prior, tutoring, if i < passes then 1 else 0)

    let rows = Array.concat [ cell 0 0 4 20; cell 0 1 32 80; cell 1 0 56 80; cell 1 1 16 20 ]
    let prior, tutoring, passed = Array.unzip3 rows
    let students = DataFrame()
    students.Add(Series.Create(prior, name = "prior"))
    students.Add(Series.Create(tutoring, name = "tutoring"))
    students.Add(Series.Create(passed, name = "passed"))
    let terms = Formula.Cross(Formula.Continuous<int>("tutoring"), Formula.Continuous<int>("prior"))
    let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms)
    let plan = question.AdjustFor([| s |]).BindOutcome(recipe, students).RequirePlan()
    let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
    let result = comparison.FitLogistic(cancellationToken = TestContext.Current.CancellationToken)

    Assert.Same(comparison, result.Comparison)
    Assert.Same(plan.Specification, result.Fit.GetFitOrThrow().Specification)
    Assert.Equal(0.45, result.Summary[0].Value, 1e-12)
    Assert.Equal(0.60, result.Summary[1].Value, 1e-12)
    Assert.Equal(0.15, result.Summary[2].Value, 1e-12)
    Assert.Equal(Math.Sqrt(173. / 32000.), result.StandardError.Value, 1e-12)
    Assert.Equal(EffectInterval.Confidence, result.Summary[2].Interval)
    Assert.Equal(Nullable 0.95, (nonNull result.Summary[2].Uncertainty).Level)
    Assert.Equal(plan.Target, result.Summary[2].Target)
    Assert.Contains("Probability difference", sprintf "%O" result, StringComparison.Ordinal)

    // F# can leave out the token, and the original entry point gives the same estimates.
    Assert.Equal(sprintf "%O" (comparison.FitGlm()), sprintf "%O" (comparison.FitLogistic()))
    let canceled = CancellationToken(canceled = true)

    let error = Assert.Throws<OperationCanceledException>(fun () -> comparison.FitLogistic canceled |> ignore)

    Assert.Equal(canceled, error.CancellationToken)
