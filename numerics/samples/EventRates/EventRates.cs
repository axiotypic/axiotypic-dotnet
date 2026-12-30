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

// Some counts cover twice as much time as others.
var events = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "events");
var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
var g = Series.Create([0d, 0, 0, 0, 1, 1, 1, 1], name: "g");
var time = Offset.LogExposure([1d, 2, 1, 1, 1, 2, 2, 1]);
var spec = Poisson(events).On(Intercept + x + g, offset: time);
var fit = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
page.Write(fit);
page.WriteLine($"Rate in group 1 divided by the rate in group 0, at the same x: {Math.Exp(fit.Coefficients[2]):F3}");

// Three tests of the same question: do the two groups have the same rate?
var group = spec.Design.Schema.Term("g");
var reduced = GeneralizedLinearModel.Fit(spec.Without(group)).GetFitOrThrow();
var score = ScoreTest.Compare(reduced, spec);
var ratio = LikelihoodRatioTest.Compare(reduced, fit);
var wald = fit.WaldTest(Contrast.ForTerm(group).EqualTo());
(string Test, double Statistic, double PValue)[] tests =
[
    ("Score", score.Statistic, score.PValue),
    ("Likelihood ratio", ratio.Statistic, ratio.PValue),
    ("Wald", wald.Statistic, wald.PValue),
];
page.WriteTable(tests, new("Test", test => test.Test), new("Statistic", test => test.Statistic), new("p-value", test => test.PValue));
