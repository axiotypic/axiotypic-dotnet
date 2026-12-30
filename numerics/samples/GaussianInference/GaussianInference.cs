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
var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([2d, 3, 6], name: "score");
var spec = Gaussian(y).On(Intercept + x, offset: Offset.Fixed([1d, -1, 2]));
var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();

// Encode the new row with the training schema, and give its offset.
ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d], name: "x")];
var rows = fit.Schema.Transform(frame);
var offset = Offset.Fixed([0d]);
var mean = fit.GetConfidenceIntervals(rows, offset, level: 0.95)[0];
var observation = fit.GetPredictionIntervals(rows, offset, level: 0.95)[0];
page.WriteLine($"Mean score at x = 2: {fit.PredictMean(rows, offset)[0]:F2}");
page.WriteLine($"95% interval for the mean: {mean.Lower:F2} to {mean.Upper:F2}");
page.WriteLine($"95% interval for a new score: {observation.Lower:F2} to {observation.Upper:F2}");

// Could the slope be 1, or 0?
var term = fit.Schema.Term("x");
var contrast = Contrast.ForTerm(term);
var estimate = fit.Estimate(contrast)[0];
var (lower, upper) = estimate.GetConfidenceInterval(level: 0.95);
var test = fit.TTest(contrast.EqualTo([1d]));
var joint = fit.WaldTest(contrast.EqualTo());
var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(term)).GetFitOrThrow();
var comparison = fit.CompareNested(reduced);
page.WriteLine($"Slope: {estimate.Estimate:F2}, 95% interval {lower:F2} to {upper:F2}");
page.WriteLine($"Is the slope 1? t = {test.Statistic:F3}, p = {test.PValue:F3}");
page.WriteLine($"Is the slope 0? Wald F = {joint.Statistic:F3}, nested F = {comparison.Statistic:F3}, p = {comparison.PValue:F3}");
