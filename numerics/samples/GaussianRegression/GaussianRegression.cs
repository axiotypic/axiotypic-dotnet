#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

// Each score includes a known shift. Fit a line to the scores after allowing for those shifts.
var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([2d, 3, 6], name: "score");
var shifts = Series.Create([1d, -1, 2], name: "baseline");
var spec = Gaussian(y).On(Intercept + x, Link.Identity, Offset.Fixed(shifts));
var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
var slope = fit.Schema.Term("x");
var change = Contrast.ForTerm(slope).EqualTo();
var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(slope)).GetFitOrThrow();

// Shuffle the residuals from the reduced fit. Three observations give six permutations.
var residuals = RegressionPermutationTest.Compare(reduced, fit.Specification,
    permutations: 6, seed: 17, scheme: PermutationScheme.FreedmanLane);

(string Name, double Statistic)[] tests =
[
    ("t", fit.TTest(change).Statistic),
    ("Wald F", fit.WaldTest(change).Statistic),
    ("Nested F", fit.CompareNested(reduced).Statistic),
    ("Partial F", residuals.Statistic),
];

DataFrame frame = [Series.Create([2d], name: "x")];
var future = fit.Schema.Transform(frame);
var offset = Offset.Fixed(Series.Create([0d], name: "baseline"));
var observation = fit.GetPredictionIntervals(future, offset, level: 0.5)[0];

// Compare with permuting the outcomes in a separate randomized experiment with a binary response.
var assignment = new DesignMatrixBuilder().Intercept().Continuous("treated", [0d, 0, 0, 1, 1, 1]).Build();
var binary = new RegressionSpec(assignment, Response.Bernoulli([0, 0, 0, 1, 1, 1]), Link.Logit);
var control = GeneralizedLinearModel.Fit(binary.Without(assignment.Schema.Term("treated"))).GetFitOrThrow();
var permuted = RegressionPermutationTest.Compare(control, binary, permutations: 999, seed: 17);

using var page = new ConsoleContentWriter(Console.Out);
page.Write(fit);
page.WriteHeading(1, "Is the slope zero?");
page.WriteTable(tests, new("Test", test => test.Name), new("Statistic", test => test.Statistic));
page.WriteLine($"The residuals were shuffled in {residuals.Permutations} orders, and {residuals.Failed} of the refits failed.");
page.WriteHeading(1, "A new score at x = 2");
page.WriteLine($"The mean is {observation.Mean:F2}. The 50% prediction interval is {observation.Lower:F2} to {observation.Upper:F2}.");
page.WriteHeading(1, "The randomized experiment");
page.WriteLine($"In {permuted.Extreme} of {permuted.Permutations} orders, the result is at least as extreme as the one observed.");
page.WriteLine($"The {(permuted.IsExact ? "exact" : "estimated")} p-value is {permuted.PValue:F3}.");
