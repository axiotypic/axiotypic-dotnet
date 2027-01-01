#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);

// Three pupils in each of four schools. Each school can have its own starting level.
var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
    categories: new CategorySet<int>([1, 2, 3, 4]));
var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
var schools = fit.Varying[0];
page.WriteLine($"Mean of the population: {fit.Coefficients[0]:F2}");
page.WriteLine($"Variance between schools: {schools.Covariance[0, 0]:F2}, within schools: {fit.Dispersion:F2}");
page.WriteLine($"Deviation of school 1: {schools.Modes[0, 0]:F2}, with an error of {schools.ModeErrors[0, 0]:F2}");
page.WriteLine($"Fitted mean of school 1: {fit.FittedValues[0]:F2}");

// Predict for one pupil of school 4 and two of school 1.
var subset = spec.SelectRows([9, 1, 0]);
var local = subset.Varying[0];
var mapped = schools.ForRows(local.Design, local.Groups);
var known = fit.PredictMean(subset.Design, [mapped]);
var shared = fit.PredictPopulationMean(subset.Design);
page.WriteLine($"With the school: {known[0]:F2}, {known[1]:F2}, {known[2]:F2}");
page.WriteLine($"Without it: {shared[0]:F2}, {shared[1]:F2}, {shared[2]:F2}");
