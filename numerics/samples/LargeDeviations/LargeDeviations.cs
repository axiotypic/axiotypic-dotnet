#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);

// Twelve people each answer four questions. Four get all of them right, six get none right, and two get some right.
int[] correct = [4, 4, 4, 4, 0, 0, 0, 0, 0, 0, 2, 1];
int[] everyone = [.. Enumerable.Range(1, 12)];
var score = Series.Create(correct, name: "score");
var person = Series.Create(everyone, name: "person", categories: new CategorySet<int>(everyone));
var quiz = Binomial(score, 4).On(Intercept + Varying(Intercept, person));

var quick = GeneralizedLinearMixedModel.Fit(quiz).GetFitOrThrow();
page.WriteLine($"Is the standard deviation too large? {quick.IsVariationOverestimated}");
page.WriteLine($"Laplace approximation: {Math.Sqrt(quick.Varying[0].Covariance[0, 0]):F1}");

var careful = GeneralizedLinearMixedModel.Fit(quiz, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 50).GetFitOrThrow();
page.WriteLine($"Quadrature with 50 nodes: {Math.Sqrt(careful.Varying[0].Covariance[0, 0]):F1}");
