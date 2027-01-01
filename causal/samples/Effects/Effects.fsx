#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildBayesian.fs"
#load "../BuildRegression.fs"
#load "../BuildPlot.fs"
#load "../References.fsx"

#r "Axiotypic.Core.dll"
#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.Statistics.Bayesian.dll"
#r "Axiotypic.Causal.Bayesian.dll"
#r "Axiotypic.Statistics.Regression.dll"
#r "Axiotypic.Causal.Regression.dll"
#r "Axiotypic.Causal.Plot.dll"
#r "Axiotypic.Drawing.dll"
#r "Axiotypic.Plot.dll"
#r "Axiotypic.Typography.dll"

#load "../TutoringStudy.fs"

open System
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Causal.Bayesian
open Axiotypic.Causal.Plot
open Axiotypic.Causal.Regression
open Axiotypic.Content
open Axiotypic.Drawing
open Axiotypic.Plot

// Fit both models to the same comparison. Only draw estimates from completed fits.
let comparison = TutoringStudy.compareTutoring ()
let fit = comparison.FitLogistic()
fit.Fit.GetFitOrThrow() |> ignore
let prior = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let draws = comparison.SampleLogistic(prior, NutsOptions(8128UL))
match draws.Posterior with
| null -> failwith (draws.Report.ToString())
| posterior ->
    if not (posterior.CheckSampling().Passed) then
        failwith "Check the Bayesian sampling diagnostics before plotting the estimates."

let effects = CausalPlot.Effects(fit.Summary, draws.Summary)
let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/causal")
let style = Figure.DefaultTextStyle 14.
let size = SizeD(840., 400.)

do
    use file = File.Create(Path.Combine(directory.FullName, "estimates.svg"))
    effects.Figure.Layout(size, style, System.Globalization.CultureInfo.InvariantCulture).WriteSvg(file)

    use page = new ConsoleContentWriter(Console.Out)
    page.WriteHeading(1, "Two estimates of the effect of tutoring")
    page.WriteLine "estimates.svg"
    page.WriteLine()
    page.WriteLine effects.Summary

    // Put the graph and its adjustment check beside the same two panels.
    let report = comparison.Plan.Report
    let diagram = CausalPlot.Diagram(report.Graph).Highlight(report).Layout(SizeD(340., 400.), style)
    use combined = File.Create(Path.Combine(directory.FullName, "tutoring.svg"))
    effects.WriteSvg(combined, diagram, size, style)

    page.WriteHeading(1, "The graph beside the same estimates")
    page.WriteLine "tutoring.svg"
    page.WriteLine()
    page.WriteLine diagram.Summary
