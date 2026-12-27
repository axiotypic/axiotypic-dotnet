#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Numerics.Regression/Axiotypic.Numerics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

// Each score includes a known shift. Fit a line to the scores after allowing for those shifts.
var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([2d, 3, 6], name: "score");
var shifts = Series.Create([1d, -1, 2], name: "baseline");
var spec = Gaussian(y).On(Intercept + x, Link.Identity, Offset.Fixed(shifts));
var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
var slope = fit.Schema.Term("x");
var change = Contrast.ForTerm(slope).EqualTo();
var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(slope)).GetFitOrThrow();
Print($"Intercept {fit.Coefficients[0]:G15}");
Print($"Slope {fit.Coefficients[1]:G15}");
Print($"Slope variance {fit.Covariance[1, 1]:G15}");
Print($"Slope t {fit.TTest(change).Statistic:G15}");
Print($"Wald F {fit.WaldTest(change).Statistic:G15}");
Print($"Nested F {fit.CompareNested(reduced).Statistic:G15}");

DataFrame frame = [Series.Create([2d], name: "x")];
var future = fit.Schema.Transform(frame);
var offset = Offset.Fixed(Series.Create([0d], name: "baseline"));
var observation = fit.GetPredictionIntervals(future, offset, level: 0.5)[0];
Print($"Mean at x = 2 {observation.Mean:G15}");
Print($"50% prediction interval {observation.Lower:G15} {observation.Upper:G15}");

// Shuffle the residuals from the reduced fit. Three observations give six permutations.
var residuals = RegressionPermutationTest.Compare(reduced, fit.Specification,
    permutations: 6, seed: 17, scheme: PermutationScheme.FreedmanLane);
Print($"Partial F {residuals.Statistic:G15}");
Print($"Residual permutations {residuals.Permutations} failed {residuals.Failed}");

// Compare with permuting the outcomes in a separate randomized experiment with a binary response.
var assignment = new DesignMatrixBuilder().Intercept().Continuous("treated", [0d, 0, 0, 1, 1, 1]).Build();
var binary = new RegressionSpec(assignment, Response.Bernoulli([0, 0, 0, 1, 1, 1]), Link.Logit);
var control = GeneralizedLinearModel.Fit(binary.Without(assignment.Schema.Term("treated"))).GetFitOrThrow();
var test = RegressionPermutationTest.Compare(control, binary, permutations: 999, seed: 17);
Print($"Exact {test.IsExact}, extreme {test.Extreme} of {test.Permutations}, p {test.PValue:G15}");

static void Print(FormattableString line) => Console.WriteLine(line.ToString(CultureInfo.InvariantCulture));
