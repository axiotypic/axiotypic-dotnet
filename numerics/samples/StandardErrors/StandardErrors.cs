#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Numerics.Regression/Axiotypic.Numerics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

// Age is measured in years relative to a reference age. Each school contributes two scores.
var ages = Series.Create([-3d, -1, 0, 2, 5, 1, -2, 4, 3, -4], name: "age");
var scores = Series.Create([-2d, 1, 3, 6, 14, 2, -4, 9, 11, -9], name: "score");
var schools = Series.Create(["A", "A", "B", "B", "C", "C", "D", "D", "E", "E"], name: "school");
var line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + ages)).GetFitOrThrow();

// Column 0 is the intercept. Column 1 gives the change in score per year.
var usual = line.GetCoefficientTest(1);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"{"Method",-7} {"Slope",10} {"Std error",11} {"df",3} {"Lower 95%",11} {"Upper 95%",11}"));
Print("Usual", usual.Estimate, usual.StandardError, usual.DegreesOfFreedom, usual.GetConfidenceInterval(0.95));
foreach (var method in new[] { ErrorMethod.UnequalVariance(), ErrorMethod.Groups(schools) })
{
    var test = line.WithErrors(method).GetCoefficientTest(1);
    Print(test.Method, test.Estimate, test.StandardError, test.DegreesOfFreedom, test.GetConfidenceInterval(0.95));
}

static void Print(string method, double slope, double error, double? df, (double Lower, double Upper) interval) =>
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{method,-7} {slope,10:F6} {error,11:F6} {df,3} {interval.Lower,11:F6} {interval.Upper,11:F6}"));
