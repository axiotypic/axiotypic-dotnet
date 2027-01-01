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

// Two to four pupils in each of six schools. Every pupil of schools 4 to 6 had a new lesson.
var score = Series.Create([0d, 1, 2, 2, 3, 4, 5, 1, 3, 4, 5, 6, 6, 8, 3, 5, 4, 4], name: "score");
var lesson = Series.Create([0d, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1], name: "lesson");
var school = Series.Create([1, 1, 1, 2, 2, 2, 2, 3, 3, 4, 4, 4, 5, 5, 6, 6, 6, 6], name: "school",
    categories: new CategorySet<int>([1, 2, 3, 4, 5, 6]));
var spec = Gaussian(score).On(Intercept + lesson + Varying(Intercept, school));
var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();

// Satterthwaite tests of the lesson, of another value of it, and of both coefficients together.
var gain = Contrast.ForColumn(fit.Schema.Columns[1]);
var both = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]), gain);
var usual = fit.GetCoefficientTest(1);
var (lower, upper) = usual.GetConfidenceInterval();
page.WriteLine($"Gain from the lesson: {usual.Estimate:F2}, 95% interval {lower:F2} to {upper:F2}");
page.WriteLine($"Is the gain 1? p = {fit.TTest(gain.EqualTo([1.0])).PValue:F3}");
page.WriteLine($"Are both coefficients 0? {fit.WaldTest(both.EqualTo([0.0, 0.0])).DenominatorDegreesOfFreedom:F2} denominator degrees of freedom");

// The Kenward-Roger adjustment also allows for the uncertainty of the variances.
var adjusted = fit.KenwardRoger.GetCoefficientTest(1);
var joint = fit.KenwardRoger.WaldTest(both.EqualTo([0.0, 0.0]));
page.WriteLine($"Satterthwaite: {usual.DegreesOfFreedom:F2} degrees of freedom, p = {usual.PValue:F3}");
page.WriteLine($"Kenward-Roger: {adjusted.DegreesOfFreedom:F2} degrees of freedom, p = {adjusted.PValue:F3}");
page.WriteLine($"Kenward-Roger, both: scaling {joint.Scaling:F2}, singular fit: {adjusted.IsFitSingular}");

// Compare the models with and without the lesson. Fit both by maximum likelihood.
var reduced = spec.Without(spec.Design.Schema.Term("lesson"));
var small = GeneralizedLinearMixedModel.Fit(reduced, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
var large = GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
var comparison = ParametricBootstrapTest.Compare(small, large, replicates: 999, seed: 123);
page.WriteLine($"Bootstrap: p = {comparison.PValue:F2}, {comparison.Failed} failed repeats");
