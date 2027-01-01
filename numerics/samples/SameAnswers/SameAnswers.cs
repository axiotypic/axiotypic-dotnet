#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);

// Ten people each answer four questions. Four people get all of them right, and six get none right.
int[] correct = [4, 4, 4, 4, 0, 0, 0, 0, 0, 0];
int[] right = [.. correct.SelectMany(n => Enumerable.Range(1, 4).Select(question => question <= n ? 1 : 0))];
int[] everyone = [.. Enumerable.Range(1, 10)];
int[] ids = [.. everyone.SelectMany(id => Enumerable.Repeat(id, 4))];
var isRight = Series.Create(right, name: "right");
var person = Series.Create(ids, name: "person", categories: new CategorySet<int>(everyone));

var quiz = GeneralizedLinearMixedModel.Fit(Bernoulli(isRight).On(Intercept + Varying(Intercept, person))).GetFitOrThrow();
page.WriteLine($"Do the groups separate the answers? {quiz.IsSeparated}");
page.WriteLine($"Standard deviation between people: {Math.Sqrt(quiz.Varying[0].Covariance[0, 0]):F0}");
