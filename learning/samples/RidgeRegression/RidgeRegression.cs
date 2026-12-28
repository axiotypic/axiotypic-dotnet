#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning/Axiotypic.MachineLearning.csproj
#:include ../RegressionStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.MachineLearning;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var leastSquares = Regressors.OrdinaryLeastSquares().Fit(RegressionStudy.Inputs, RegressionStudy.Targets);
var ridge = RegressionStudy.FitRidge();

// Both models take the original input. The pipeline applies its training scale to the new row.
var query = RegressionStudy.Query;
Console.WriteLine($"Input scale = {ridge.Standardizer.Scales[0]:R}");
Console.WriteLine($"Least squares at 2 = {leastSquares.Predict(query)[0]:R}");
Console.WriteLine($"Ridge at 2 = {ridge.Predict(query)[0]:R}");
