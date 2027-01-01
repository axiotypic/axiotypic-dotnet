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

// Two groups with equal exposure and 12 independent counts each.
var counts = Series.Create([2, 1, 3, 4, 2, 1, 5, 2, 3, 4, 2, 1, 4, 5, 3, 6, 4, 3, 2, 7, 5, 4, 3, 6], name: "events");
var treated = Series.Create([0d, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1], name: "treated");
var spec = Poisson(counts).On(Intercept + treated);
var rates = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
var group = rates.Schema.Term("treated");

// Simulate counts from the model without the group, and refit both models to them.
var reduced = GeneralizedLinearModel.Fit(spec.Without(group)).GetFitOrThrow();
var test = ParametricBootstrapTest.Compare(reduced, rates, replicates: 999, seed: 17);
page.WriteLine($"Nested test: statistic {test.Statistic:F3}, p = {test.PValue:F3}, {test.Failed} failed repeats");

// Draw whole rows with replacement, and refit the model to each sample.
var pairs = PairsBootstrap.ConfidenceIntervals(rates, replicates: 1999, seed: 173, contrast: Contrast.ForTerm(group));
var interval = pairs.Intervals[0];
page.WriteLine($"Log rate ratio: {interval.Estimate:F3}, 95% interval {interval.Lower:F3} to {interval.Upper:F3}");
page.WriteLine($"Failed refits: {pairs.Failed}");
