#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Modeling/Axiotypic.Statistics.Modeling.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// The mean number of points is 3 in team A, 6 in B and 9 in C.
var points = Series.Create([2d, 4, 5, 7, 8, 10], name: "points");
var team = Series.Create(["A", "A", "B", "B", "C", "C"], name: "team",
    categories: new CategorySet<string>(["A", "B", "C"]));

var fromA = Gaussian(points).On(Intercept + team);
var fromB = Gaussian(points).On(Intercept + Categorical(team, Coding.Treatment("B")));
var fromMean = Gaussian(points).On(Intercept + Categorical(team, Coding.Sum()));
var each = Gaussian(points).On(Categorical(team, Coding.Indicators()));

// These are the least squares coefficients of each model. All four give the mean of the team in every row.
Show("fromA", fromA, [3, 3, 6]);
Show("fromB", fromB, [6, -3, 3]);
Show("fromMean", fromMean, [6, -3, 0]);
Show("each", each, [3, 6, 9]);

static void Show(string name, RegressionSpec spec, double[] coefficients)
{
    var schema = spec.Design.Schema;
    var means = spec.PredictMean(schema.BindCoefficients(coefficients));
    Console.WriteLine($"{name}: {string.Join(", ", schema.Columns)}");
    Console.WriteLine($"  Fitted values: {string.Join(", ", means)}");
}
