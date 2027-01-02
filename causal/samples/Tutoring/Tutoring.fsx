#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames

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

// Show the verdict on the inputs. The log odds advisory applies to every model that includes tutoring.
let decision (report: ModelCheck) =
    if report.Passed then
        "Pass"
    else
        report.Diagnostics
        |> Seq.filter (fun d -> d.Severity <> ModelSeverity.Advisory)
        |> Seq.map (fun d ->
            match d.Code with
            | ModelCode.OmittedParent
            | ModelCode.UnexpectedInput -> $"{d.Code} ({d.Variables[0].Id})"
            | _ -> string d.Code)
        |> String.concat ", "

let check predictors (terms: TermSet) =
    let spec = Formula.Bernoulli("passed").On(terms).Bind(students)
    {| Predictors = predictors; Effect = question.CheckOutcome(spec); Direct = graph.CheckMechanism(passed, spec) |}

let checks =
    [
        check "Tutoring" (Formula.Intercept + t)
        check "Tutoring, prior" (Formula.Intercept + t + s)
        check "Tutoring, prior, practice" (Formula.Intercept + t + s + m)
        check "Tutoring, prior, reply" (Formula.Intercept + t + s + r)
        check "Prior, practice" (Formula.Intercept + s + m)
    ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write graph
    page.WriteHeading(1, "Which predictors pass each check?")
    page.WriteTable(
        checks,
        ContentColumn("Predictors", _.Predictors),
        ContentColumn("Total effect", fun check -> decision check.Effect),
        ContentColumn("Direct inputs", fun check -> decision check.Direct)
    )
