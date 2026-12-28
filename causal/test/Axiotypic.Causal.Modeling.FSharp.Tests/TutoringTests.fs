// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Modeling.FSharp.Tests.TutoringTests

open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Modeling
open Axiotypic.Numerics
open Xunit

[<Fact>]
let ``Adjustment and parent coverage answer different questions for each tutoring model`` () =
    let builder = DagBuilder()
    let prior = builder.Observed "prior"
    let tutoring = builder.Observed "tutoring"
    let practice = builder.Observed "practice"
    let passed = builder.Observed "passed"
    let reply = builder.Observed "reply"

    let graph =
        builder
            .Arrow(prior, tutoring)
            .Arrow(prior, passed)
            .Arrow(tutoring, practice)
            .Arrow(practice, passed)
            .Arrow(tutoring, passed)
            .Arrow(tutoring, reply)
            .Arrow(passed, reply)
            .Build()

    let question = graph.TotalEffect(tutoring, passed)
    let students = DataFrame()
    students.Add(Series.Create([| 0; 1; 0; 1 |], name = "tutoring"))
    students.Add(Series.Create([| 0; 0; 1; 1 |], name = "prior"))
    students.Add(Series.Create([| 0; 1; 1; 0 |], name = "practice"))
    students.Add(Series.Create([| 0; 1; 1; 1 |], name = "passed"))
    students.Add(Series.Create([| 1; 0; 0; 1 |], name = "reply"))
    let t = Formula.Continuous<int>("tutoring")
    let s = Formula.Continuous<int>("prior")
    let m = Formula.Continuous<int>("practice")
    let r = Formula.Continuous<int>("reply")

    let codes (check: ModelCheck) =
        check.Diagnostics |> Seq.filter (fun d -> d.Severity = ModelSeverity.Failure) |> Seq.map _.Code |> Seq.toArray

    let check (terms: TermSet) (effect: ModelCode array) (local: ModelCode array) =
        let spec = Formula.Bernoulli("passed").On(terms).Bind(students)
        let outcome = question.CheckOutcome(spec)
        let mechanism = graph.CheckMechanism(passed, spec)
        Assert.Equal<ModelCode>(effect, codes outcome)
        Assert.Equal<ModelCode>(local, codes mechanism)
        Assert.Equal(Array.isEmpty effect, outcome.Passed)
        Assert.Equal(Array.isEmpty local, mechanism.Passed)

    check (Formula.Intercept + t) [| ModelCode.OpenBackDoor |] [| ModelCode.OmittedParent; ModelCode.OmittedParent |]
    check (Formula.Intercept + t + s) [||] [| ModelCode.OmittedParent |]
    check (Formula.Intercept + t + s + m) [| ModelCode.BlockedCausalPath |] [||]

    check
        (Formula.Intercept + t + s + r)
        [| ModelCode.OutcomeDescendant; ModelCode.OpenedCollider |]
        [| ModelCode.UnexpectedInput; ModelCode.OmittedParent |]

    check (Formula.Intercept + s + m) [| ModelCode.TreatmentAbsent |] [| ModelCode.OmittedParent |]

    let spec = Formula.Bernoulli("passed").On(Formula.Intercept + Formula.Cross(t, s)).Bind(students)

    let mapped = VariableMap.Create().Map(prior, "prior")
    let result = question.AdjustFor([| prior |]).CheckOutcome(spec, mapped)
    Assert.True result.Passed
    Assert.Equal<Variable>([| prior |], (nonNull result.Formula).Variables)
    Assert.True(graph.CheckMechanism(passed, spec, mapped, MechanismMode.Review).Passed)
    Assert.Equal<ModelCode>(
        [| ModelCode.TreatmentInteraction; ModelCode.ConditionalOddsRatio |],
        result.Diagnostics |> Seq.map _.Code
    )
