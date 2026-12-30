#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);

// Each of four schools has two groups of students. Each group answered 20 questions after some hours of practice.
var correct = Series.Create([18, 19, 17, 17, 3, 2, 3, 10], name: "correct");
var hours = Series.Create([14d, 10, 10, 12, 4, 0, 6, 3], name: "hours");
var school = Series.Create([1, 1, 2, 2, 3, 3, 4, 4], name: "school", categories: new CategorySet<int>([1, 2, 3, 4]));
var scores = Binomial(correct, 20).On(Intercept + hours + Varying(Intercept, school));

var usual = GeneralizedLinearMixedModel.Fit(scores).GetFitOrThrow();
var wider = GeneralizedLinearMixedModel.Fit(scores, new MixedFitOptions { UseSeveralStarts = true }).GetFitOrThrow();
foreach (var (name, fit) in new[] { ("One start", usual), ("Several starts", wider) })
{
    page.WriteLine($"{name}: log likelihood {fit.LogLikelihood:F2}, slope {fit.Coefficients[1]:F2}");
    page.WriteLine($"  Standard deviation between schools: {Math.Sqrt(fit.Varying[0].Covariance[0, 0]):F2}");
}
