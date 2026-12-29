#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// Age is measured in years relative to a reference age. Each school contributes two scores.
var ages = Series.Create([-3d, -1, 0, 2, 5, 1, -2, 4, 3, -4], name: "age");
var scores = Series.Create([-2d, 1, 3, 6, 14, 2, -4, 9, 11, -9], name: "score");
var schools = Series.Create(["A", "A", "B", "B", "C", "C", "D", "D", "E", "E"], name: "school");
var line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + ages)).GetFitOrThrow();

// Column 0 is the intercept. Column 1 gives the change in score per year.
var usual = line.GetCoefficientTest(1);
var robust = new[] { ErrorMethod.UnequalVariance(), ErrorMethod.Groups(schools) }.Select(method => line.WithErrors(method).GetCoefficientTest(1));
(string Method, double Slope, double Error, double? Degrees, (double Lower, double Upper) Limits)[] rows =
[
    ("Usual", usual.Estimate, usual.StandardError, usual.DegreesOfFreedom, usual.GetConfidenceInterval(0.95)),
    .. robust.Select(test => (test.Method, test.Estimate, test.StandardError, (double?)test.DegreesOfFreedom, test.GetConfidenceInterval(0.95))),
];

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(rows,
    new("Method", row => row.Method),
    new("Slope", row => row.Slope),
    new("Std. error", row => row.Error),
    new("df", row => row.Degrees),
    new("Lower 95%", row => row.Limits.Lower),
    new("Upper 95%", row => row.Limits.Upper));
