// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#r "Axiotypic.Core.dll"
#r "Axiotypic.Content.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Causal.dll"
#r "Axiotypic.Causal.Modeling.dll"
#r "Axiotypic.Causal.Plot.dll"
#r "Axiotypic.Drawing.dll"
#r "Axiotypic.Typography.dll"
#r "Axiotypic.Plot.dll"

open System
open System.IO
open Axiotypic.Causal
open Axiotypic.Causal.Plot
open Axiotypic.DataFrames
open Axiotypic.Drawing
open Axiotypic.Plot

let builder = DagBuilder()
let interest = builder.Latent "interest"
let study = builder.Observed "study"
let result = builder.Observed "result"
let graph = builder.Arrow(interest, study).Arrow(interest, result).Build()
let layout = DagLayout.Layered(graph).Pin(interest, x = 160., y = 40.)
let diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(study, "Study time")
let mutable trail: OpenTrail | null = null

if graph.IsDSeparated(study, result, [||], &trail) then failwith "Expected an open trail through interest."

let write (bytes: byte array) = printfn "%s" (Convert.ToBase64String bytes)

let draw (view: DiagramLayout) =
    if view.ToString() <> Axiotypic.Content.TextContentWriter.Render(view) then
        failwith "Different diagram descriptions."
    use stream = new MemoryStream()
    SvgWriter.Write(view.Picture, stream)
    write (stream.ToArray())

let render (spec: DagDiagram) = draw (spec.Layout(SizeD(320., 180.), Figure.CreateDefaultTextStyle 14.))

render (diagram.Highlight(nonNull trail))

let exam = DagBuilder()
let prior = exam.Observed "prior"
let tutoring = exam.Observed "tutoring"
let passed = exam.Observed "passed"
let dag = exam.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed).Build()
let question = dag.TotalEffect(tutoring, passed)
let original = CausalPlot.Diagram dag
let adjusted = original.Highlight(question.CheckAdjustment [| prior |])
render (original.Highlight(question.CheckAdjustment [||]))
render (adjusted.AdjustmentView())
render (adjusted.Intervene(tutoring, value = 1.))
// A typed value converts by itself or through a factory.
render (adjusted.InterveneAt(tutoring, "yes"))
render (adjusted.InterveneAt(tutoring, 9007199254740993L))
render (adjusted.InterveneAt(tutoring, value = SeriesValue.FromInt32 1))
render (adjusted.InterveneAt(tutoring, DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks 1L))

// The arrows of this graph cross in declaration order, and one of them skips a layer.
let course = DagBuilder()
let ability = course.Observed "ability"
let support = course.Observed "support"
let homework = course.Observed "homework"
let attendance = course.Observed "attendance"
let grade = course.Observed "grade"

let school =
    course
        .Arrow(ability, attendance)
        .Arrow(support, homework)
        .Arrow(homework, grade)
        .Arrow(attendance, grade)
        .Arrow(ability, grade)
        .Build()

let reordered = CausalPlot.Diagram school
render reordered

// The layout chooses the page here. One label breaks at a line break and the other at a space.
let sideways =
    adjusted
        .WithLayout(DagLayout.Layered(dag).WithDirection DiagramDirection.LeftToRight)
        .WithLabel(tutoring, "Weekly\ntutoring")
        .WithLabel(prior, "Prior attainment")
        .WithMaximumLabelWidth(80.)

let intervention = sideways.Intervene(tutoring, value = 1.).Layout(Figure.CreateDefaultTextStyle 14.)

draw (sideways.Layout(Figure.CreateDefaultTextStyle 14.))
draw intervention

for view in [ reordered.Layout(SizeD(320., 180.), Figure.CreateDefaultTextStyle 14.); intervention ] do
    write (Text.Encoding.UTF8.GetBytes view.Summary)
