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

// Each score includes a known adjustment. Fit a line to the scores after allowing for it.
var x = Series.Create([-1d, 0, 1], name: "x");
var y = Series.Create([2d, 3, 6], name: "score");
var spec = Gaussian(y).On(Intercept + x, offset: Offset.Fixed([1d, -1, 2]));
var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
page.WriteLine($"Intercept {fit.Coefficients[0]:F2}, slope {fit.Coefficients[1]:F2}");
page.WriteLine($"Variance of the slope {fit.Covariance[1, 1]:F2}, of the noise {fit.ResidualVariance:F2}");

// The formula decides whether there is an intercept.
var x3 = Series.Create([1d, 2, 3], name: "x");
var y3 = Series.Create([3d, 4, 5], name: "y");
var line = GeneralizedLinearModel.FitGaussian(Gaussian(y3).On(Intercept + x3)).GetFitOrThrow();
var throughZero = GeneralizedLinearModel.FitGaussian(Gaussian(y3).On(x3)).GetFitOrThrow();
page.WriteLine($"Slope with an intercept {line.Coefficients[1]:F2}, without one {throughZero.Coefficients[0]:F2}");

// Print a result directly.
var ages = Series.Create([-3d, -1, 0, 2, 5, 1, -2, 4, 3, -4], name: "age");
var scores = Series.Create([-2d, 1, 3, 6, 14, 2, -4, 9, 11, -9], name: "score");
var result = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + ages));
page.WriteHeading(1, "Scores by age");
page.Write(result);

// Change the digits.
page.WriteHeading(1, "With four digits");
page.WriteLine(TextContentWriter.Render(result, new ContentOptions { MaxDigits = 4 }).Split('\n')[4].TrimEnd());
