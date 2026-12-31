#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

using var page = new ConsoleContentWriter(Console.Out);

// By what factor does a time grow for each step of a size?
var sizes = new DesignMatrixBuilder().Intercept().Continuous("log size", [0d, 1, 2, 3, 4]).Build();
var minutes = Response.Gaussian([2.1, 3.9, 9.5, 14.8, 41]);
var times = Glm.Fit(GlmSpec.Gamma(sizes, minutes, MeanLink.Log)).GetFitOrThrow();
page.WriteLine($"Gamma: the time grows by a factor of {Math.Exp(times.Coefficients[1]):F3}");
page.WriteLine($"Standard deviation as a proportion of the mean: {Math.Sqrt(times.Dispersion!.Value):F3}");

// The variance need not follow a named law. Here it is proportional to the mean to the power of 1.5.
var law = VarianceLaw.Custom("power 1.5", mean => Math.Pow(mean, 1.5), lowestMean: 0);
var quasi = Glm.Fit(GlmSpec.Quasi(sizes, minutes, MeanLink.Log, law)).GetFitOrThrow();
page.WriteLine($"Power of 1.5: the time grows by a factor of {Math.Exp(quasi.Coefficients[1]):F3}");
