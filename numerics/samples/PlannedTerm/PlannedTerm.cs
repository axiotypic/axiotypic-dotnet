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

// One copy of the plan has nine pupils.
double[] scores = [40, 50, 60, 40, 50, 60, 40, 50, 60];
double[] lessons = [1, 1, 1, 0, 0, 0, 0, 0, 0];
double[] means = [.. scores.Zip(lessons, (score, lesson) => 20 + (0.6 * score) + (5 * lesson))];

var earlier = Series.Create(scores, name: "earlier");
var lesson = Series.Create(lessons, name: "lesson");
var plan = Gaussian(Series.Create(means, name: "score")).On(Intercept + earlier + lesson);

var planned = PlannedTermTest.Create(plan, plan.Design.Schema.Term("lesson"), standardDeviation: 8);
page.WriteLine($"Power with 45 pupils: {planned.GetPower(size: 5):F3}");
page.WriteLine($"Copies for a power of 0.8: {planned.FindSize(target: 0.8).Size}");
var result = planned.GetResult(size: 11);
page.WriteLine($"Power with 99 pupils: {result.Power:F3}");
page.WriteLine($"Share that the lesson explains: {result.ExplainedShare:F3}");

// The means can also come from coefficients. These numbers are only a placeholder with one value for each pupil.
var rows = Gaussian(Series.Create(new double[9], name: "score")).On(Intercept + earlier + lesson);
var coefficients = rows.Design.Schema.BindCoefficients([20, 0.6, 5]);
var fromCoefficients = rows.WithResponse(Response.Gaussian(rows.PredictMean(coefficients)));
var same = PlannedTermTest.Create(fromCoefficients, rows.Design.Schema.Term("lesson"), standardDeviation: 8);
page.WriteLine($"Power from the coefficients: {same.GetPower(size: 11):F3}");
