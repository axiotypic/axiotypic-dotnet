// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Modeling.FSharp.Tests.TutoringTests

open System
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Xunit

[<Fact>]
let ``Adjustment and parent coverage answer different questions for each tutoring model`` () =
    let builder = DagBuilder()
    let prior = builder.AddObservedVariable "prior"
    let tutoring = builder.AddObservedVariable "tutoring"
    let practice = builder.AddObservedVariable "practice"
    let passed = builder.AddObservedVariable "passed"
    let reply = builder.AddObservedVariable "reply"

    builder.AddArrow(prior, tutoring)
    builder.AddArrow(prior, passed)
    builder.AddArrow(tutoring, practice)
    builder.AddArrow(practice, passed)
    builder.AddArrow(tutoring, passed)
    builder.AddArrow(tutoring, reply)
    builder.AddArrow(passed, reply)
    let graph = builder.Build()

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
    Assert.Contains("The model passed the check.", sprintf "%O" result, StringComparison.Ordinal)
    Assert.Equal<DagVariable>([| prior |], (nonNull result.Formula).Variables)
    Assert.True(graph.CheckMechanism(passed, spec, mapped, MechanismMode.Review).Passed)
    Assert.Equal<ModelCode>(
        [| ModelCode.TreatmentInteraction; ModelCode.ConditionalOddsRatio |],
        result.Diagnostics |> Seq.map _.Code
    )

[<Fact>]
let ``Both interventions average over the same two hundred students`` () =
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
    let binding = question.AdjustFor([| s |]).BindOutcome(recipe, students)
    Assert.True binding.Report.Passed
    Assert.True binding.DataReport.Passed
    let plan = binding.RequirePlan()
    let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
    let odds p = log (p / (1.0 - p))
    let beta = [| odds 0.2; odds 0.4 - odds 0.2; odds 0.7 - odds 0.2; odds 0.8 - odds 0.7 - odds 0.4 + odds 0.2 |]
    let values = comparison.Predict(plan.Specification.Design.Schema.BindCoefficients(ReadOnlySpan beta))
    Assert.Equal(0.45, values[0].Value, 12)
    Assert.Equal(0.60, values[1].Value, 12)
    Assert.Equal(EffectMeasure.ProbabilityDifference, values[2].Measure)
    Assert.Equal(0.15, values[2].Value, 12)

    let wrong = question.AdjustFor([||]).BindOutcome(recipe, students)
    let success, missing = wrong.TryGetPlan()
    Assert.False success
    Assert.Null missing

[<Fact>]
let ``A checked formula binds the same comparison as the declared set`` () =
    let builder = DagBuilder()
    let t = builder.AddObservedVariable "tutoring"
    let s = builder.AddObservedVariable "prior"
    let y = builder.AddObservedVariable "passed"
    builder.AddArrow(s, t)
    builder.AddArrow(s, y)
    builder.AddArrow(t, y)
    let question = builder.Build().TotalEffect(t, y)
    let students = DataFrame()
    students.Add(Series.Create([| 0; 1; 0; 1 |], name = "tutoring"))
    students.Add(Series.Create([| 0; 0; 1; 1 |], name = "band"))
    students.Add(Series.Create([| 0; 1; 1; 1 |], name = "passed"))
    let tutoring = Formula.Continuous<int>("tutoring")
    let band = Formula.Continuous<int>("band")
    let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + Formula.Cross(tutoring, band))
    let names = VariableMap.Create().Map(s, "band")

    match question.FindAdjustmentSet().Formula with
    | null -> Assert.Fail "Prior attainment identifies the effect."
    | adjustment ->
        let direct = adjustment.BindOutcome(recipe, students, names)
        let declared = question.AdjustFor(adjustment.Variables).BindOutcome(recipe, students, map = names)
        Assert.Equal<DagVariable>([| s |], nonNull direct.Report.DeclaredAdjustment)
        Assert.Equal(declared.Report.ToString(), direct.Report.ToString())
        Assert.Equal(declared.DataReport.ToString(), direct.DataReport.ToString())
        Assert.Equal(declared.RequirePlan().Target, direct.RequirePlan().Target)

        // Leaving out prior attainment cannot pass just because the formula was checked.
        let omitted =
            adjustment.BindOutcome(Formula.Bernoulli("passed").On(Formula.Intercept + tutoring), students, names)
        Assert.Contains(omitted.Report.Diagnostics, fun d -> d.Code = ModelCode.SetMismatch)
        Assert.False(fst (omitted.TryGetPlan()))

// F# infers the types of the arguments only if OutcomeBinder has a single BindOutcome.
let private bind question recipe rows = OutcomeBinder.BindOutcome(question, recipe, rows)

[<Fact>]
let ``A function can bind a question without type annotations`` () =
    let builder = DagBuilder()
    let t = builder.AddObservedVariable "t"
    let y = builder.AddObservedVariable "y"
    builder.AddArrow(t, y)
    let question = builder.Build().TotalEffect(t, y)
    let rows = DataFrame()
    rows.Add(Series.Create([| 0; 1; 0; 1 |], name = "t"))
    rows.Add(Series.Create([| 0; 1; 1; 0 |], name = "y"))
    let recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int>("t"))
    Assert.True(fst ((bind question recipe rows).TryGetPlan()))
