#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

using var page = new ConsoleContentWriter(Console.Out);

// Four counts of visits in each of two groups.
var groups = new DesignMatrixBuilder().Intercept().Continuous("group", [0d, 0, 0, 0, 1, 1, 1, 1]).Build();
var visits = GlmSpec.Create(groups, Response.Poisson([12, 31, 18, 7, 25, 48, 19, 36]), MeanLink.Log, VarianceLaw.Poisson);
var model = Glm.Fit(visits).GetFitOrThrow();
var strict = model.WithDispersion(Dispersion.Fixed(1));
page.WriteLine($"Poisson variance: p = {strict.GetCoefficientTest(1).PValue:F5}");

// Estimate how much more the counts vary, and allow for it.
var scaled = model.WithDispersion(Dispersion.Pearson);
page.WriteLine($"Dispersion {scaled.Dispersion:F2}: p = {scaled.GetCoefficientTest(1).PValue:F2}");
var interval = scaled.GetConfidenceIntervals(groups)[0];
page.WriteLine($"First group: a mean of {interval.Mean:F1}, from {interval.Lower:F1} to {interval.Upper:F1}");

// The same question as a comparison of two models.
var smaller = Glm.Fit(visits.Without(groups.Schema.Term("group"))).GetFitOrThrow();
var comparison = scaled.Compare(smaller);
var (first, second) = (comparison.NumeratorDegreesOfFreedom, comparison.DenominatorDegreesOfFreedom);
page.WriteLine($"Comparison of models: F = {comparison.Statistic:F2} on {first} and {second} df, p = {comparison.PValue:F2}");
