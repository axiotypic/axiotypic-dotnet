#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildPlot.fs"
#load "../References.fsx"

#r "Axiotypic.Causal.Plot.dll"
#r "Axiotypic.Drawing.dll"
#r "Axiotypic.Typography.dll"
#r "Axiotypic.Typography.Fonts.DejaVuSans.dll"

open System
open System.IO
open Axiotypic.Causal
open Axiotypic.Causal.Plot
open Axiotypic.Content
open Axiotypic.Drawing
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/causal")

// An unmeasured interest in the subject can affect both study time and the exam result.
let builder = DagBuilder()
let interest = builder.Latent "interest"
let study = builder.Observed "study"
let result = builder.Observed "result"
let graph = builder.Arrow(interest, study).Arrow(interest, result).Build()
let layout = DagLayout.Layered(graph).Pin(interest, x = 160., y = 40.)
let diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(study, "Study time")
let mutable trail: OpenTrail | null = null

let highlighted = if graph.IsDSeparated(study, result, [||], &trail) then diagram else diagram.Highlight(nonNull trail)

// Prior attainment is a measured common cause. Compare the two ways to block the path through it.
let exam = DagBuilder()
let prior = exam.Observed "prior"
let tutoring = exam.Observed "tutoring"
let passed = exam.Observed "passed"
let dag = exam.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed).Build()
let question = dag.TotalEffect(tutoring, passed)
let original = CausalPlot.Diagram dag
let openCheck = question.CheckAdjustment [||]
let adjusted = original.Highlight(question.CheckAdjustment [| prior |])

do
    use page = new ConsoleContentWriter(Console.Out)

    let save name (title: string) (picture: DagDiagram) =
        let view = picture.Layout(SizeD(320., 180.), TextStyle(DejaVuSans.Regular, 14.))
        use file = File.Create(Path.Combine(directory.FullName, name))
        SvgWriter.Write(view.Picture, file, SvgOptions(Title = title, Description = view.Summary))
        page.WriteHeading(1, title)
        page.WriteLine name
        page.WriteLine()
        page.WriteLine view.Summary

    save "interest.svg" "A common cause of study time and exam results" highlighted
    save "unadjusted.svg" "Tutoring without adjustment" (original.Highlight openCheck)
    page.Write openCheck.Report
    save "adjustment.svg" "Adjust for prior attainment" (adjusted.AdjustmentView())
    save "intervention.svg" "Give everyone tutoring" (adjusted.Intervene(tutoring, value = 1.))
