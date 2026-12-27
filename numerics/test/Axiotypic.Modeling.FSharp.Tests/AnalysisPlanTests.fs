// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The public members of an analysis plan, called from F#. The C# tests check the rules in detail.
module Axiotypic.Modeling.FSharp.Tests.AnalysisPlanTests

open System
open Axiotypic.Modeling
open Axiotypic.Numerics
open Xunit

let internal effect =
    let at12 = Profile.Empty.With("age", 12.0)
    Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A"))

let internal plan (quantity: Estimand) =
    let age = Formula.Continuous<float>("age", Center.At 10.0)

    let group = Formula.Categorical<string>("group", Coding.Treatment "A", [| "A"; "B"; "C" |])

    let formula = Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group)

    AnalysisPlan
        .Create("task-success-v1", formula)
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(quantity)

let private study (groups: string) (ages: float array) (successes: int array) (trials: int) =
    let ids = Array.init (groups.Length * ages.Length) (fun i -> $"row{i}")
    let labels = Seq.collect (fun group -> Array.create ages.Length (string group)) groups |> Seq.toArray
    let ages = Seq.collect (fun _ -> ages) groups |> Seq.toArray

    let frame =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create(ids, name = "cell"),
            ReadOnlySeries.Create(ages, name = "age"),
            ReadOnlySeries.Create(labels, name = "group"),
            ReadOnlySeries.Create(successes, name = "successes"),
            ReadOnlySeries.Create(Array.create ids.Length trials, name = "trials")
        )

    StudyData.FromFrame("study", "v1", frame).WithUnit("age", "year")

let private request (seed: uint64) ages trials =
    RunRequest.Original(seed).WithExpectedGrid(BinomialGrid.Create([| "A"; "B"; "C" |], ages, trials))

let private codes (check: PlanCheck) = [ for issue in check.Issues -> issue.Code, issue.IsBlocking ]

/// Binds a plan to the original study and to the replication, which has other ages and another order of the rows.
let internal bindBoth (plan: AnalysisPlan) =
    let original = study "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10
    let replication = study "CBA" [| 10.0; 12.0; 14.0 |] [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |] 20

    [|
        plan.Bind(original, request 4101UL [| 8.0; 10.0; 12.0 |] 10)
        plan.Bind(replication, request 9203UL [| 10.0; 12.0; 14.0 |] 20)
    |]

[<Fact>]
let ``One plan gives the same weights in two studies with different grids`` () =
    let bound = bindBoth (plan effect)

    Assert.All(
        bound,
        fun analysis ->
            let quantity = analysis.Resolve "B-A-at-12"
            Assert.Equal<float>([| 0.0; 0.0; 1.0; 0.0; 2.0; 0.0 |], quantity.Contrast.RowSpan(0).ToArray())
            Assert.Equal(5.0, quantity.UnitPriorVariance)
            Assert.Equal(6, analysis.Rank)
    )

    Assert.Equal([ 4101UL; 9203UL ], [ for analysis in bound -> analysis.Request.Seed ])

[<Fact>]
let ``The check and the binding refuse a study without its grid`` () =
    let plan = plan effect
    let data = study "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10
    let check = plan.Check(data, RunRequest.Original 1UL)
    Assert.Equal([ RunIssueCode.ExpectedGridRequired, true ], codes check)
    Assert.Throws<InvalidOperationException>(fun () -> check.ThrowIfInvalid()) |> ignore

    Assert.Throws<InvalidOperationException>(fun () -> plan.Bind(data, RunRequest.Original 1UL) |> ignore) |> ignore

[<Fact>]
let ``Permission to extrapolate changes only whether the range is an obstacle`` () =
    let data = study "ABC" [| 8.0; 10.0 |] [| 2; 3; 3; 5; 4; 6 |] 10
    let request = request 1UL [| 8.0; 10.0 |] 10
    let outside blocking = List.replicate 2 (RunIssueCode.OutsideObservedRange, blocking)
    Assert.Equal(outside true, codes ((plan effect).Check(data, request)))
    let permitted = (plan (effect.AllowExtrapolation())).Bind(data, request)
    Assert.Equal(2, permitted.Issues.Count)
    Assert.All(permitted.Resolve("B-A-at-12").Support, fun item -> Assert.True item.IsExtrapolated)
