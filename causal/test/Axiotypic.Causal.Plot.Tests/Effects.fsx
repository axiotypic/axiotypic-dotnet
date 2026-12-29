// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Core.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"
#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.Statistics.Modeling.dll"
#r "Axiotypic.Statistics.Regression.dll"
#r "Axiotypic.Statistics.Bayesian.dll"
#r "Axiotypic.Content.dll"
#r "Axiotypic.Causal.dll"
#r "Axiotypic.Causal.Modeling.dll"
#r "Axiotypic.Causal.Regression.dll"
#r "Axiotypic.Causal.Bayesian.dll"
#r "Axiotypic.Causal.Plot.dll"
#r "Axiotypic.Plot.dll"
#r "Axiotypic.Drawing.dll"
#r "Axiotypic.Typography.dll"
#r "Axiotypic.Typography.Fonts.DejaVuSans.dll"

open System
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Causal
open Axiotypic.Causal.Bayesian
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Plot
open Axiotypic.Causal.Regression
open Axiotypic.Drawing
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let builder = DagBuilder()
let t = builder.Observed "tutoring"
let s = builder.Observed "prior"
let y = builder.Observed "passed"
let graph = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build()
let question = graph.TotalEffect(t, y)

let cell prior tutoring passes count = Array.init count (fun i -> prior, tutoring, if i < passes then 1 else 0)
let rows = Array.concat [ cell 0 0 4 20; cell 0 1 32 80; cell 1 0 56 80; cell 1 1 16 20 ]
let prior, tutoring, passed = Array.unzip3 rows
let students = DataFrame()
students.Add(Series.Create(prior, name = "prior"))
students.Add(Series.Create(tutoring, name = "tutoring"))
students.Add(Series.Create(passed, name = "passed"))
let terms = Formula.Cross(Formula.Continuous<int>("tutoring"), Formula.Continuous<int>("prior"))
let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms)
let plan = question.AdjustFor([| s |]).BindOutcome(recipe, students).RequirePlan()
let comparison = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
let normal = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let fit = comparison.FitGlm()
let draws = comparison.SampleLogistic(normal, NutsOptions(8128UL))
let effects = CausalPlot.Effects(fit.Summary, draws.Summary)
if effects.ToString() <> Axiotypic.Content.TextContentWriter.Render(effects) then
    failwith "Different effect descriptions."

if not (Seq.forall2 (=) effects.Rows (Seq.append fit.Summary draws.Summary)) then
    failwith "The figure changed the estimates."

let style = TextStyle(DejaVuSans.Regular, 14.)
let size = SizeD(840., 400.)
let diagram = CausalPlot.Diagram(graph).Highlight(plan.Report).Layout(SizeD(340., 400.), style)

let render () =
    use stream = new MemoryStream()
    effects.Figure.WriteSvg(stream)
    printfn "%s" (Convert.ToBase64String(stream.ToArray()))
    stream.SetLength(0L)
    effects.WriteSvg(stream, diagram, size, style)
    printfn "%s" (Convert.ToBase64String(stream.ToArray()))

render ()
