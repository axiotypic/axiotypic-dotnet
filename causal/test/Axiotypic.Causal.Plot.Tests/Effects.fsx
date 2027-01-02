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

#load "TutoringStudy.fs"

open System
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Causal.Bayesian
open Axiotypic.Causal.Plot
open Axiotypic.Causal.Regression
open Axiotypic.Drawing
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let comparison = TutoringStudy.compareTutoring ()
let normal = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let fit = comparison.FitLogistic()
let draws = comparison.SampleLogistic(normal, NutsOptions(8128UL))
let effects = CausalPlot.Effects(fit.Summary, draws.Summary)
if effects.ToString() <> Axiotypic.Content.TextContentWriter.Render(effects) then
    failwith "Different effect descriptions."

if not (Seq.forall2 (=) effects.Rows (Seq.append fit.Summary draws.Summary)) then
    failwith "The figure changed the estimates."

let style = TextStyle(DejaVuSans.Regular, 14.)
let size = SizeD(840., 400.)
let report = comparison.Plan.Report
let diagram = CausalPlot.Diagram(report.Graph).Highlight(report).Layout(SizeD(340., 400.), style)

let render () =
    use stream = new MemoryStream()
    effects.Figure.WriteSvg(stream)
    printfn "%s" (Convert.ToBase64String(stream.ToArray()))
    stream.SetLength(0L)
    effects.WriteSvg(stream, diagram, size, style)
    printfn "%s" (Convert.ToBase64String(stream.ToArray()))

render ()
