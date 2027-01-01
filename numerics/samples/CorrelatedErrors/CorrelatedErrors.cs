#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

using var page = new ConsoleContentWriter(Console.Out);
var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2]).Build();
var spec = new RegressionSpec(design, Response.Gaussian([1d, 5, 4]), Link.Identity);

// The first two errors have a part in common. The numbers 4, 6 and 9 identify the rows.
var matrix = new NumericMatrix<double>([1, 1, 0, 1, 2, 0, 0, 0, 1], 3, 3);
var errors = new ObservationCovariance([4, 6, 9], matrix.AsReadOnlyTensorSpan());
var fit = GeneralizedLeastSquares.Fit(spec, [4, 6, 9], errors, CovarianceScale.Known).GetFitOrThrow();
var ordinary = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
page.WriteLine($"Slope: {fit.Coefficients[1]:F3}, or {ordinary.Coefficients[1]:F3} by ordinary least squares");

// The variance of the second mean, and of a new observation at the same x.
var means = fit.MeanCovariance(design);
var predictions = fit.PredictiveCovariance(design, [4, 6, 9], errors);
page.WriteLine($"Variance of the mean {means[1, 1]:F1}, of a new observation {predictions[1, 1]:F1}");
