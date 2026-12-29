#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Regression/Axiotypic.Causal.Regression.csproj
#:include ../TutoringStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Regression;
using Axiotypic.Content;

var result = TutoringStudy.Compare().FitGlm();
result.Fit.GetFitOrThrow();

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(result.Summary,
    new("Measure", row => row.Measure),
    new("Estimate", row => row.Value),
    new("Lower 95%", row => row.Lower),
    new("Upper 95%", row => row.Upper));
page.WriteLine($"The standard error of the difference is {result.StandardError:F4}.");
