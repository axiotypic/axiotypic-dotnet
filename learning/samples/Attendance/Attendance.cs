#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Modeling/Axiotypic.MachineLearning.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Modeling;

var hours = Col.Named<double>("hours");
var site = Col.Named<string>("site");
var score = Col.Named<double>("score");

ReadOnlyDataFrame visits =
[
    ReadOnlySeries.Create([0d, 2, 0, 2, double.NaN], "hours"),
    ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
    ReadOnlySeries.Create([5d, 8, 6, 7, 6], "score"),
];

var features = Features.Combine(
    hours.ImputeMean().Standardize(),
    site.Trim().Treatment(reference: "A", levels: ["A", "B"]));
var plan = features.Then(Regressors.Ridge(penalty: 1));

// Keep the first four visits for training. Only case 005 belongs to test fold 0.
var split = Splits.FromAssignments([-1, -1, -1, -1, 0]);
var report = FrameValidation.CrossValidate(plan, visits, score, split, Metrics.RootMeanSquaredError);

// Fit on the same four visits and predict without a score column.
var fitted = plan.Fit(visits.SliceRows(0, 4), target: score);
ReadOnlyDataFrame next =
[
    ReadOnlySeries.Create([" B "], "site"),
    ReadOnlySeries.Create([2d], "hours"),
];

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"The predicted score for case 005 is {report.Predictions[4]:F2}.");
page.WriteLine($"The root mean squared error is {report.PooledScore:F2}.");
page.WriteLine($"The predicted score for two hours at site B is {fitted.Predict(next)[0]:F2}.");
