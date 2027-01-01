#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);
var age = Series.Create([8d, 10, 12, 8, 10, 12], name: "age");
var hits = Series.Create([2, 3, 4, 3, 5, 7], name: "hits");
var spec = Binomial(hits, 10).On(Intercept + Continuous(age, Center.Mean));

// Keep the settings that you asked for and what the solver did.
var controls = new CountFitOptions { MaxIterations = 80, Tolerance = 1e-10 };
var run = GeneralizedLinearModel.FitBinomial(spec, controls);
page.WriteLine($"Status: {run.Record.Status}");

// Save the record on its own, and read it again.
using var file = new MemoryStream();
run.Record.Save(file);
file.Position = 0;
page.WriteLine($"Status in the file: {FitRecord.Load(file).Status}");
page.WriteLine($"Slope: {run.GetFitOrThrow().Coefficients[1]:F3}");

// Stop a fit. Here the token is canceled before the fit starts.
using var source = new CancellationTokenSource();
source.Cancel();
try
{
    GeneralizedLinearModel.FitBinomial(spec, controls, source.Token);
}
catch (OperationCanceledException)
{
    page.WriteLine($"The fit was canceled");
}
