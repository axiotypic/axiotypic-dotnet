#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// A formula has an intercept only if you write one.
var x = Series.Create([1d, 2, 3], name: "x");
var y = Series.Create([3d, 4, 5], name: "y");
var line = Gaussian(y).On(Intercept + x); // y = a + b x
var throughZero = Gaussian(y).On(x);      // y = b x
ShowFit("With an intercept", line);
ShowFit("Without one", throughZero);

// Let the slope of age differ by group.
var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["C", "A", "B"]));
var scores = Series.Create([2d, 3, 4, 3, 5, 7, 4, 6, 8], name: "score");
var direct = Gaussian(scores).On(Intercept + age * group);
var centered = Gaussian(scores).On(Intercept + Continuous(age, Center.Mean) * Effect(group));
ShowColumns("Crossed", direct);
ShowRow("Crossed", direct);
ShowRow("Centered", centered);

// Declare a formula over names once, then bind it to each training frame.
var a = Formula.Continuous<double>("age", Center.Mean);
var g = Formula.Categorical<string>("group");
var recipe = Formula.Gaussian("score").On(Formula.Intercept + a * g);
DataFrame training = [age, group, scores];
var bound = recipe.Bind(training);
ShowRow("Bound by name", bound);

// Terms follow their first declaration. Here the interaction comes before the main effects.
var reordered = Formula.Gaussian("score").On(Formula.Intercept + Formula.Interaction(a, g) + a + g);
ShowColumns("Interaction first", reordered.Bind(training));

static void ShowFit(string label, RegressionSpec spec)
{
    var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
    var terms = spec.Design.Schema.Columns.Select(column => $"{column.DisplayName} {fit.Coefficients[column.Index]:F2}");
    Console.WriteLine($"{label}: {string.Join(", ", terms)}");
}

static void ShowColumns(string label, RegressionSpec spec) =>
    Console.WriteLine($"{label}: {string.Join(", ", spec.Design.Schema.Columns)}");

static void ShowRow(string label, RegressionSpec spec) =>
    Console.WriteLine($"{label}, B at age 12: {string.Join(", ", spec.Design.RowSpan(5).ToArray())}");
