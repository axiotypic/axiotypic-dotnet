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
let private prior = builder.Observed "prior"
let private tutoring = builder.Observed "tutoring"
let private passed = builder.Observed "passed"
let private reply = builder.Observed "reply"

let private question =
    builder
        .Arrow(prior, tutoring)
        .Arrow(prior, passed)
        .Arrow(tutoring, passed)
        .Arrow(tutoring, reply)
        .Arrow(passed, reply)
        .Build()
        .TotalEffect(tutoring, passed)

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
