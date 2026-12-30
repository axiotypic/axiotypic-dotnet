#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

using var page = new ConsoleContentWriter(Console.Out);

// Six independent participants were allocated at random to two equal groups. The outcome is binary.
var assignment = new DesignMatrixBuilder().Intercept().Continuous("treated", [0d, 0, 0, 1, 1, 1]).Build();
var binary = new RegressionSpec(assignment, Response.Bernoulli([0, 0, 0, 1, 1, 1]), Link.Logit);
var control = GeneralizedLinearModel.Fit(binary.Without(assignment.Schema.Term("treated"))).GetFitOrThrow();
var test = RegressionPermutationTest.Compare(control, binary, permutations: 999, seed: 17);
page.WriteLine($"Any order: exact {test.IsExact}, statistic {test.Statistic:F3}");
page.WriteLine($"At least as extreme: {test.Extreme} of {test.Permutations}, p = {test.PValue:F3}");

// Suppose instead that participants 0 and 3, 1 and 4, and 2 and 5 are matched pairs. Shuffle within each pair.
var paired = RegressionPermutationTest.Compare(control, binary, permutations: 999, seed: 17, blocks: [0, 1, 2, 0, 1, 2]);
page.WriteLine($"Within pairs: exact {paired.IsExact}, p = {paired.PValue:F3}");
