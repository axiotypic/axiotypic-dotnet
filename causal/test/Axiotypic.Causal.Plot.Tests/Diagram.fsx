// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#r "Axiotypic.Causal.dll"
#r "Axiotypic.Causal.Modeling.dll"
#r "Axiotypic.Causal.Plot.dll"
#r "Axiotypic.Drawing.dll"
#r "Axiotypic.Typography.dll"
#r "Axiotypic.Typography.Fonts.DejaVuSans.dll"

open System
open System.IO
open Axiotypic.Causal
open Axiotypic.Causal.Plot
open Axiotypic.Drawing
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let builder = DagBuilder()
let interest = builder.Latent "interest"
let study = builder.Observed "study"
let result = builder.Observed "result"
let graph = builder.Arrow(interest, study).Arrow(interest, result).Build()
let layout = DagLayout.Layered(graph).Pin(interest, x = 160., y = 40.)
let diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(study, "Study time")
let mutable trail: OpenTrail | null = null

if graph.IsDSeparated(study, result, [||], &trail) then failwith "Expected an open trail through interest."

let render (spec: DagDiagram) =
    let view = spec.Layout(SizeD(320., 180.), TextStyle(DejaVuSans.Regular, 14.))
    use stream = new MemoryStream()
    SvgWriter.Write(view.Picture, stream)
    printfn "%s" (Convert.ToBase64String(stream.ToArray()))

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
