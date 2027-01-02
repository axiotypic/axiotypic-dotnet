// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.IO
open System.Text
open Axiotypic.Causal
open Axiotypic.Causal.Plot
open Axiotypic.Drawing
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let check condition (message: string) = if not condition then failwith message

let contains (expected: string) (text: string) =
    check (text.Contains(expected, StringComparison.Ordinal)) ("'" + expected + "' in '" + text + "'")

let arrows (items: DiagramArrow seq) =
    items |> Seq.map (fun arrow -> arrow.From.Id + " -> " + arrow.To.Id) |> Seq.toList

let style = TextStyle(DejaVuSans.Regular, 14.)

let layout title (picture: DagDiagram) =
    let view = picture.Layout(SizeD(320., 180.), style)
    use stream = new MemoryStream()
    SvgWriter.Write(view.Picture, stream, SvgOptions(Title = title, Description = view.Summary))
    let image = Encoding.UTF8.GetString(stream.ToArray())
    contains ("<title>" + title + "</title>") image
    Console.WriteLine(title)
    Console.WriteLine(view.Summary)
    view

// The Diagram sample. An unmeasured interest in the subject can affect both study time and the exam result.
let builder = DagBuilder()
let interest = builder.AddLatentVariable "interest"
let study = builder.AddObservedVariable "study"
let result = builder.AddObservedVariable "result"
builder.AddArrow(interest, study)
builder.AddArrow(interest, result)
let graph = builder.Build()
let mutable trail: OpenTrail | null = null
check (not (graph.IsDSeparated(study, result, [||], &trail))) "The common cause connects the two."
let position = DagLayout.Layered(graph).Pin(interest, x = 160., y = 40.)
let labelled = CausalPlot.Diagram(graph).WithLayout(position).WithLabel(study, "Study time")
let common = labelled.Highlight(nonNull trail) |> layout "A common cause"
contains "study <- interest -> result" common.Summary
check (common.Arrows |> Seq.forall _.IsHighlighted) "Both arrows belong to the trail."

// Prior attainment is a measured common cause. Each view hides a different arrow and moves nothing.
let exam = DagBuilder()
let prior = exam.AddObservedVariable "prior"
let tutoring = exam.AddObservedVariable "tutoring"
let passed = exam.AddObservedVariable "passed"
exam.AddArrow(prior, tutoring)
exam.AddArrow(prior, passed)
exam.AddArrow(tutoring, passed)
let dag = exam.Build()
let question = dag.TotalEffect(tutoring, passed)
let diagram = CausalPlot.Diagram dag
let failed = diagram.Highlight(question.CheckAdjustment [||]) |> layout "Tutoring without adjustment"
contains "Adjustment criterion failed" failed.Summary
contains "tutoring <- prior -> passed" failed.Summary
let adjusted = diagram.Highlight(question.CheckAdjustment [| prior |])
let adjustment = adjusted.AdjustmentView() |> layout "Adjust for prior attainment"
let intervention = adjusted.Intervene(tutoring, value = 1.) |> layout "Give everyone tutoring"
contains "prior [observed] [adjusted]" adjustment.Summary
contains "Adjustment criterion passed" adjustment.Summary
check (arrows adjustment.HiddenArrows = [ "tutoring -> passed" ]) adjustment.Summary
check (arrows intervention.HiddenArrows = [ "prior -> tutoring" ]) intervention.Summary
check (adjustment.Caption = "Adjustment check hides the first arrow on each causal path.") adjustment.Summary
check (intervention.Caption = "Intervention at 1 hides arrows into the treatment.") intervention.Summary

for before, after in Seq.zip failed.Nodes intervention.Nodes do
    check (before.Bounds = after.Bounds) (after.Variable.Id + " must not move.")

// The layout chooses the page. The label breaks over two lines, and every arrow points right.
let across =
    diagram
        .WithLayout(DagLayout.Layered(dag).WithDirection DiagramDirection.LeftToRight)
        .WithLabel(prior, "Prior attainment")
        .WithMaximumLabelWidth(80.)
        .Layout(style)

check (across.Picture.Size.Width > across.Picture.Size.Height) "The diagram must be wider than it is high."

for arrow in across.Arrows do
    check (arrow.Points[0].X < arrow.Points[arrow.Points.Length - 1].X) (arrow.To.Id + " must be on the right.")

// An estimate can come from any program. The plot needs only its rows, and no estimator.
let labels =
    EffectLabels(Treated = "tutoring = 1", Control = "tutoring = 0", Target = "All 200 training rows, equally weighted")

let row measure value = EffectRow(measure, value, labels)

let interval = UncertaintyInterval.Confidence(level = 0.95, lower = 0.0058893, upper = 0.2941107)

let change = EffectRow(EffectMeasure.ProbabilityDifference, 0.15, labels, interval)

// The original constructor still works. It cannot say what the level is.
let unrecorded =
    EffectRow(
        EffectMeasure.ProbabilityDifference,
        0.15,
        "tutoring = 1",
        "tutoring = 0",
        "All 200 training rows, equally weighted",
        EffectInterval.Confidence,
        lower = Nullable 0.0058893,
        upper = Nullable 0.2941107
    )

let plot difference =
    CausalPlot.Effects(
        [| row EffectMeasure.ControlProbability 0.45; row EffectMeasure.TreatedProbability 0.6; difference |]
    )

let effects = plot change
contains "The probability difference is 0.15. 95% confidence interval from 0.0058893 to 0.294111." effects.Summary
contains "Confidence interval from 0.0058893 to 0.294111. Its level is unknown." (plot unrecorded).Summary
Console.WriteLine(effects.Summary)
