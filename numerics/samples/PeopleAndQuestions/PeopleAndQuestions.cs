#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);

// Of 25 people with two questions each, eight get none right, nine get one right and eight get both right.
int[] right = [.. Enumerable.Repeat(0, 8), .. Enumerable.Repeat(1, 9), .. Enumerable.Repeat(2, 8)];
int[] people = [.. Enumerable.Range(1, 25)];
var correct = Series.Create(right, name: "correct");
var person = Series.Create(people, name: "person", categories: new CategorySet<int>(people));
var tests = Binomial(correct, 2).On(Intercept + Varying(Intercept, person));

// Laplace uses one point for each person. Quadrature uses 25 here.
var laplace = GeneralizedLinearMixedModel.Fit(tests).GetFitOrThrow();
var better = GeneralizedLinearMixedModel.Fit(tests, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 25).GetFitOrThrow();
page.WriteLine($"Standard deviation between people, Laplace: {Math.Sqrt(laplace.Varying[0].Covariance[0, 0]):F2}");
page.WriteLine($"Standard deviation between people, quadrature: {Math.Sqrt(better.Varying[0].Covariance[0, 0]):F2}");

// Now each person answers a hard question and then an easy one.
int[] hard = [.. Enumerable.Repeat(0, 14), .. Enumerable.Repeat(1, 11)];
int[] easy = [.. Enumerable.Repeat(0, 5), .. Enumerable.Repeat(1, 9), .. Enumerable.Repeat(0, 2), .. Enumerable.Repeat(1, 9)];
var answer = Series.Create([.. hard, .. easy], name: "answer");
var isEasy = Series.Create([.. Enumerable.Repeat(0d, 25), .. Enumerable.Repeat(1d, 25)], name: "easy");
var who = Series.Create([.. people, .. people], name: "person", categories: new CategorySet<int>(people));
var answers = Bernoulli(answer).On(Intercept + isEasy + Varying(Intercept, who));

var options = new MixedFitOptions { Method = MixedModelMethod.AdaptiveQuadrature };
var usual = GeneralizedLinearMixedModel.Fit(answers, options).GetFitOrThrow();
var faster = options with { CovarianceMethod = MixedCovarianceMethod.KnownVariances };
var known = GeneralizedLinearMixedModel.Fit(answers, faster).GetFitOrThrow();
foreach (var fit in new[] { usual, known })
{
    page.WriteLine($"Standard error of the easy question, {fit.CovarianceMethod}: {Math.Sqrt(fit.Covariance[1, 1]):F2}");
}
