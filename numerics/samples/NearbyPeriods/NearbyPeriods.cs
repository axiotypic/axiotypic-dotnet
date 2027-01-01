#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);
var ages = Series.Create([-3d, -1, 0, 2, 5, 1, -2, 4, 3, -4], name: "age");
var scores = Series.Create([-2d, 1, 3, 6, 14, 2, -4, 9, 11, -9], name: "score");
var line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + ages)).GetFitOrThrow();

// Suppose that each row is a month. The sequence checks that none is out of order, skipped or repeated.
DateTime[] dates = [.. Enumerable.Range(0, 10).Select(i => new DateTime(2024, 1, 1).AddMonths(i))];
var months = PeriodSequence.Create(dates, ResamplingFrequency.Monthly);

var drift = line.WithErrors(ErrorMethod.NearbyPeriods(months)).GetCoefficientTest(1);
var (lower, upper) = drift.GetConfidenceInterval(level: 0.95);
page.WriteLine($"Method: {drift.Method}, {drift.DegreesOfFreedom} degree of freedom");
page.WriteLine($"Slope: {drift.Estimate:F3}, 95% interval {lower:F2} to {upper:F2}");

// Draw runs of three neighboring months instead, and refit the line to each sample.
var blocks = BlockBootstrap.ConfidenceIntervals(line, months, blockLength: 3, replicates: 1999, seed: 236);
var slope = blocks.Intervals[1];
page.WriteLine($"Blocks: {blocks.Method}, {blocks.Failed} failed refits, 95% interval {slope.Lower:F2} to {slope.Upper:F2}");
