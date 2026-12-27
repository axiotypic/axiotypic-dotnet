// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Modeling.FSharp.Tests.TutoringTests

open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Modeling
open Axiotypic.Numerics
open Xunit

[<Fact>]
let ``Tutoring requires different predictors for adjustment and the mechanism`` () =
    let builder = DagBuilder()
    let prior = builder.Observed "prior"
    let tutoring = builder.Observed "tutoring"
    let practice = builder.Observed "practice"
    let passed = builder.Observed "passed"
    let reply = builder.Observed "reply"

    let dag =
        builder
            .Arrow(prior, tutoring)
            .Arrow(prior, passed)
            .Arrow(tutoring, practice)
            .Arrow(practice, passed)
            .Arrow(tutoring, passed)
            .Arrow(tutoring, reply)
            .Arrow(passed, reply)
            .Build()

    let students = DataFrame()
    students.Add(Series.Create([| 0; 1; 0; 1 |], name = "tutoring"))
    students.Add(Series.Create([| 0; 0; 1; 1 |], name = "prior"))
    students.Add(Series.Create([| 0; 1; 1; 1 |], name = "practice"))
    students.Add(Series.Create([| 1; 0; 1; 0 |], name = "reply"))
    students.Add(Series.Create([| 0; 1; 0; 1 |], name = "exam"))

    let question = dag.TotalEffect(tutoring, passed)
    let names = VariableMap.Create().Map(passed, "exam")
    let t = Formula.Continuous<int> "tutoring"
    let s = Formula.Continuous<int> "prior"
    let m = Formula.Continuous<int> "practice"
    let r = Formula.Continuous<int> "reply"
    let bind (terms: TermSet) = Formula.Bernoulli("exam").On(Formula.Intercept + terms).Bind students

    let failures (check: ModelCheck) =
        check.Report.Diagnostics
        |> Seq.filter (fun d -> d.Severity <> ModelSeverity.Advisory)
        |> Seq.map _.Code
        |> Seq.toList

    let check (terms: TermSet) outcome mechanism =
        let spec = bind terms
        Assert.Equal<ModelCode>(outcome, failures (question.CheckOutcome(spec, names)))
        Assert.Equal<ModelCode>(mechanism, failures (dag.CheckMechanism(passed, spec, names = names)))

    check t [ ModelCode.OpenBackDoor ] [ ModelCode.OmittedParent; ModelCode.OmittedParent ]
    check (t + s) [] [ ModelCode.OmittedParent ]
    check (t + s + m) [ ModelCode.BlockedCausalPath ] []
    check
        (t + s + r)
        [ ModelCode.OutcomeDescendant; ModelCode.OpenedCollider ]
        [ ModelCode.OmittedParent; ModelCode.UnexpectedInput ]
    check (s + m) [ ModelCode.TreatmentAbsent ] [ ModelCode.OmittedParent ]

    let spec = bind (t * s)
    let outcome = question.AdjustFor([| prior |]).CheckOutcome(spec, names)
    Assert.Equal<Variable>([| prior |], (nonNull outcome.Formula).Variables)
    Assert.True(dag.CheckMechanism(passed, spec, MechanismMode.Review, names).Report.Passed)
