#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Bayesian/Axiotypic.Causal.Bayesian.csproj
#:project ../../src/Axiotypic.Causal.Regression/Axiotypic.Causal.Regression.csproj
#:project ../../src/Axiotypic.Causal.Plot/Axiotypic.Causal.Plot.csproj
#:include ../TutoringStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Bayesian;
using Axiotypic.Causal.Plot;
using Axiotypic.Causal.Regression;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;

// Fit both models to the same comparison. Only draw estimates from completed fits.
var comparison = TutoringStudy.Compare();
var fit = comparison.FitLogistic();
fit.Fit.GetFitOrThrow();
var draws = comparison.SampleLogistic(new Normal(0, 2), new NutsOptions(8128));
var posterior = draws.Posterior ?? throw new InvalidOperationException(draws.Report.ToString());
if (!posterior.CheckSampling().Passed)
{
    throw new InvalidOperationException("Check the Bayesian sampling diagnostics before plotting the estimates.");
}

var effects = CausalPlot.Effects(fit.Summary, draws.Summary);
var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/causal");
var style = Figure.DefaultTextStyle(14);
var size = new SizeD(840, 400);
using (var file = File.Create(Path.Combine(directory.FullName, "estimates.svg")))
{
    effects.Figure.Layout(size, style, System.Globalization.CultureInfo.InvariantCulture).WriteSvg(file);
}

using var page = new ConsoleContentWriter(Console.Out);
page.WriteHeading(1, "Two estimates of the effect of tutoring");
page.WriteLine("estimates.svg");
page.WriteLine();
page.WriteLine(effects.Summary);

// Put the graph and its adjustment check beside the same two panels.
var report = comparison.Plan.Report;
var diagram = CausalPlot.Diagram(report.Graph).Highlight(report).Layout(new SizeD(340, 400), style);
using (var file = File.Create(Path.Combine(directory.FullName, "tutoring.svg")))
{
    effects.WriteSvg(file, diagram, size, style);
}

page.WriteHeading(1, "The graph beside the same estimates");
page.WriteLine("tutoring.svg");
page.WriteLine();
page.WriteLine(diagram.Summary);
