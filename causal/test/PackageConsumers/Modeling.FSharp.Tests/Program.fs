// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.Globalization
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling

let checkText (expected: string) (actual: string) =
    if actual <> expected then failwith ("Expected '" + expected + "', got '" + actual + "'.")

    Console.WriteLine actual

let decision (report: ModelCheck) =
    if report.Passed then
        "Pass"
    else
        let finding (d: ModelDiagnostic) =
            match d.Code with
            | ModelCode.OmittedParent
            | ModelCode.UnexpectedInput -> d.Code.ToString() + " (" + (Seq.exactlyOne d.Variables).Id + ")"
            | code -> code.ToString()

        let findings = report.Diagnostics |> Seq.filter (fun d -> d.Severity <> ModelSeverity.Advisory)
        String.Join(", ", findings |> Seq.map finding)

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

let checkModel (terms: TermSet) total direct =
    let spec = Formula.Bernoulli("passed").On(terms).Bind(students)
    checkText total (decision (question.CheckOutcome(spec)))
    checkText direct (decision (graph.CheckMechanism(passed, spec)))

// The same five regressions as the Tutoring sample. The first decision is about the total effect of tutoring and the
// second about the direct causes of passing.
checkModel (Formula.Intercept + t) "OpenBackDoor" "OmittedParent (prior), OmittedParent (practice)"
checkModel (Formula.Intercept + t + s) "Pass" "OmittedParent (practice)"
checkModel (Formula.Intercept + t + s + m) "BlockedCausalPath" "Pass"

checkModel
    (Formula.Intercept + t + s + r)
    "OutcomeDescendant, OpenedCollider"
    "UnexpectedInput (reply), OmittedParent (practice)"

checkModel (Formula.Intercept + s + m) "TreatmentAbsent" "OmittedParent (tutoring)"

// A rejected model gives no plan to fit. The exception keeps the evidence.
let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + t + s + r)
let rejected = question.AdjustFor([| prior |]).BindOutcome(recipe, students)

let codes =
    try
        rejected.RequirePlan() |> ignore
        failwith "RequirePlan returned a plan for a rejected model."
    with :? OutcomeBindingException as error ->
        error.Binding.Report.Diagnostics
        |> Seq.filter (fun d -> d.Severity = ModelSeverity.Failure)
        |> Seq.map _.Code.ToString()
        |> Seq.sortWith (fun a b -> String.CompareOrdinal(a, b))

checkText "OpenedCollider, OutcomeDescendant, SetMismatch" (String.Join(", ", codes))

// A formula from the graph check binds without a repeat of the set.
match question.FindAdjustmentSet().Formula with
| null -> failwith "Prior attainment is enough."
| adjustment ->
    let accepted = Formula.Bernoulli("passed").On(Formula.Intercept + t + s)
    checkText "All 4 training rows, equally weighted" (adjustment.BindOutcome(accepted, students).RequirePlan().Target)

// Predict for the 200 students without a fitter. These coefficients are the log odds of the four observed pass rates,
// 20%, 40%, 70% and 80%, so the standardized values follow by hand.
let logOdds probability = Math.Log(probability / (1. - probability))
let comparison = TutoringStudy.compareTutoring ()
let low, high = logOdds 0.2, logOdds 0.7

let beta =
    comparison.Plan.Specification.Design.Schema.BindCoefficients(
        ReadOnlySpan [| low; logOdds 0.4 - low; high - low; logOdds 0.8 - high - logOdds 0.4 + low |]
    )

let checkRow (row: EffectRow) (measure: EffectMeasure) (expected: float) =
    if not (abs (row.Value - expected) <= 1e-12) || row.Interval <> EffectInterval.None then
        failwith ("Expected " + expected.ToString("R") + " and no interval, got " + row.Value.ToString("R"))

    checkText (measure.ToString()) (row.Measure.ToString())
    checkText "tutoring = 1, tutoring = 0" (row.Treated + ", " + row.Control)
    checkText "All 200 training rows, equally weighted" row.Target
    Console.WriteLine(row.Value.ToString("F6", CultureInfo.InvariantCulture))

let rows = comparison.Predict beta
checkRow rows[0] EffectMeasure.ControlProbability 0.45
checkRow rows[1] EffectMeasure.TreatedProbability 0.60
checkRow rows[2] EffectMeasure.ProbabilityDifference 0.15
