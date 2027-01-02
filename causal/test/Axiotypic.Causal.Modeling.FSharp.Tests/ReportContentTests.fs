// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Modeling.FSharp.Tests.ReportContentTests

open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Xunit

let private builder = DagBuilder()
let private prior = builder.AddObservedVariable "prior"
let private tutoring = builder.AddObservedVariable "tutoring"
let private passed = builder.AddObservedVariable "passed"
let private reply = builder.AddObservedVariable "reply"

builder.AddArrow(prior, tutoring)
builder.AddArrow(prior, passed)
builder.AddArrow(tutoring, passed)
builder.AddArrow(tutoring, reply)
builder.AddArrow(passed, reply)
let private question = builder.Build().TotalEffect(tutoring, passed)

let private t = Formula.Continuous<int>("tutoring")
let private s = Formula.Continuous<int>("prior")
let private r = Formula.Continuous<int>("reply")

let private students (tutored: int array) =
    let frame = DataFrame()
    frame.Add(Series.Create(tutored, name = "tutoring"))
    frame.Add(Series.Create([| 0; 0; 1; 1 |], name = "prior"))
    frame.Add(Series.Create([| 0; 1; 1; 1 |], name = "passed"))
    frame.Add(Series.Create([| 1; 0; 0; 1 |], name = "reply"))
    frame

let private lines (blocks: string list) = String.concat "\n\n" blocks + "\n"

[<Fact>]
let ``A passing check says so`` () =
    let recipe = Formula.Gaussian<int>("passed").On(Formula.Intercept + t + s)
    let check = question.CheckOutcome(recipe.Bind(students [| 0; 1; 0; 1 |]))

    Assert.True check.Passed
    Assert.Equal(lines [ "The model passed the check." ], string check)

[<Fact>]
let ``A failing check lists every finding with its variables and path`` () =
    let recipe = Formula.Gaussian<int>("passed").On(Formula.Intercept + t + r)
    let check = question.CheckOutcome(recipe.Bind(students [| 0; 1; 0; 1 |]))

    let expected =
        lines
            [
                "The model failed the check."
                "Warning: Failure (OutcomeDescendant). Remove this descendant of the outcome. Affected variable reply. Path passed -> reply."
                "Warning: Failure (OpenBackDoor). Try blocking this path with an observed variable and check the entire set again. "
                + "Affected variable prior. Path tutoring <- prior -> passed."
                "Warning: Failure (OpenedCollider). Remove the inputs that open this path and check the remaining set. "
                + "Affected variable reply. Path tutoring -> reply <- passed."
            ]

    Assert.False check.Passed
    Assert.Equal(expected, check.ToString())
    Assert.Contains("(`OpenBackDoor`). ", MarkdownContentWriter.Render check)

[<Fact>]
let ``A failed binding names the treatment and the row without support`` () =
    let recipe = Formula.Gaussian<int>("passed").On(Formula.Intercept + t + s)
    let binding = question.AdjustFor([| prior |]).BindOutcome(recipe, students [| 0; 1; 0; 0 |])

    let expected =
        lines
            [
                "The data failed the checks."
                "Warning: Failure (EmptyStratum). Both treatment levels must occur for this combination of baseline inputs. "
                + "Affected variable prior. Source 'tutoring'. Row 2 (zero-based)."
            ]

    Assert.Equal(lines [ "The model passed the check." ], string binding.Report)
    Assert.Equal(expected, string binding.DataReport)
    Assert.Equal(expected, TextContentWriter.Render binding.DataReport)

[<Fact>]
let ``The exception for a missing plan explains the finding`` () =
    let recipe = Formula.Gaussian<int>("passed").On(Formula.Intercept + t + s)
    let binding = question.AdjustFor([| prior |]).BindOutcome(recipe, students [| 0; 1; 0; 0 |])
    let error = Assert.Throws<OutcomeBindingException>(fun () -> binding.RequirePlan() |> ignore)

    Assert.Equal(
        "No comparison plan. Check the graph and data reports for EmptyStratum.\n\n"
        + "Warning: Failure (EmptyStratum). Both treatment levels must occur for this combination of baseline inputs. "
        + "Affected variable prior. Source 'tutoring'. Row 2 (zero-based).",
        error.Message
    )

let private noPlan (code: ModelCode) (binding: OutcomeBinding) =
    match binding.TryGetPlan() with
    | true, _ -> failwith "The binding has a plan."
    | false, plan -> Assert.Null plan

    let error = Assert.Throws<OutcomeBindingException>(fun () -> binding.RequirePlan() |> ignore)
    Assert.Same(binding, error.Binding)
    Assert.StartsWith($"No comparison plan. Check the graph and data reports for {code}.\n", error.Message)

[<Fact>]
let ``A model without the treatment does not claim that the data supports the comparison`` () =
    let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + s)
    let binding = question.BindOutcome(recipe, students [| 0; 0; 0; 0 |])

    Assert.False binding.DataReport.Passed
    Assert.Empty binding.DataReport.Diagnostics
    Assert.Equal(BindingStatus.NotEvaluated, binding.DataReport.Status)
    Assert.Equal(BindingStatus.NotEvaluated, binding.DataReport.TreatmentSupport)

    Assert.Equal(
        lines
            [ "The data checks are incomplete. Treatment support was not checked. The graph report gives the reason." ],
        string binding.DataReport
    )

    noPlan ModelCode.TreatmentAbsent binding

[<Fact>]
let ``The graph and the data can each pass when the other fails`` () =
    let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + t + s)
    let mismatch = question.AdjustFor([||]).BindOutcome(recipe, students [| 0; 1; 0; 1 |])
    Assert.False mismatch.Report.Passed
    Assert.True mismatch.DataReport.Passed
    Assert.Equal(BindingStatus.Passed, mismatch.DataReport.Status)
    Assert.Equal(lines [ "The data passed the checks." ], string mismatch.DataReport)
    noPlan ModelCode.SetMismatch mismatch

    let sparse = question.AdjustFor([| prior |]).BindOutcome(recipe, students [| 0; 1; 0; 0 |])
    Assert.True sparse.Report.Passed
    Assert.Equal(BindingStatus.Failed, sparse.DataReport.Status)
    Assert.Equal(BindingStatus.Failed, sparse.DataReport.TreatmentSupport)
    noPlan ModelCode.EmptyStratum sparse
