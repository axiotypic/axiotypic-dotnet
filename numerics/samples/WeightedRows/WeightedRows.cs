#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

using var page = new ConsoleContentWriter(Console.Out);

// Each score is the mean of a class. The middle class has twice as many pupils, so its mean has half the variance.
var design = new DesignMatrixBuilder().Intercept().Continuous("hours", [0d, 1, 2]).Build();
var classes = new RegressionSpec(design, Response.Gaussian([1d, 4, 4]), Link.Identity);
var byPrecision = Glm.Fit(GlmSpec.From(classes, ObservationWeights.Precision([1d, 2, 1]))).GetFitOrThrow();

// Now the same numbers say that two pupils had the middle score, and that there are four pupils.
var byFrequency = Glm.Fit(GlmSpec.From(classes, ObservationWeights.Frequency([1, 2, 1]))).GetFitOrThrow();
(string Weights, ExtendedGlmFit Fit)[] fits = [("Precision", byPrecision), ("Frequency", byFrequency)];
page.WriteTable(fits,
    new("Weights", row => row.Weights),
    new("Slope", row => row.Fit.Coefficients[1]),
    new("Variance", row => row.Fit.Dispersion),
    new("Variance of the slope", row => row.Fit.Covariance[1, 1]),
    new("df", row => row.Fit.DegreesOfFreedom));

// 30 of 40 treated people recovered, and 20 of 40 others.
var treated = new DesignMatrixBuilder().Intercept().Continuous("treated", [1d, 1, 0, 0]).Build();
var spec = GlmSpec.Create(treated, Response.Bernoulli([1, 0, 1, 0]), MeanLink.Logit, VarianceLaw.Binomial,
    weights: ObservationWeights.Frequency([30, 10, 20, 20]));
var people = Glm.Fit(spec).GetFitOrThrow();
page.WriteLine($"Odds ratio: {Math.Exp(people.Coefficients[1]):F3}");

// If everyone treated had recovered, there would be no finite estimate.
var everyone = GlmSpec.Create(treated, Response.Bernoulli([1, 0, 1, 0]), MeanLink.Logit, VarianceLaw.Binomial,
    weights: ObservationWeights.Frequency([40, 0, 20, 20]));
page.WriteLine(Describe(spec));
page.WriteLine(Describe(everyone));

static string Describe(GlmSpec spec) => Glm.Fit(spec) switch
{
    ExtendedGlmResult.Fitted => "Fitted",
    ExtendedGlmResult.Failure { Error: ExtendedGlmError.Separated } => "There is no finite estimate",
    ExtendedGlmResult.Failure failure => $"No fit: {failure}",
};
