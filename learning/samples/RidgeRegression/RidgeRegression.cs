#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning/Axiotypic.MachineLearning.csproj
#:include ../RegressionStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.MachineLearning;

var leastSquares = Regressors.OrdinaryLeastSquares().Fit(RegressionStudy.Inputs, RegressionStudy.Targets);
var ridge = RegressionStudy.FitRidge();

// Both models take the original input. The pipeline applies its training scale to the new row.
var query = RegressionStudy.Query;
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"The input scale is {ridge.Standardizer.Scales[0]}.");
page.WriteLine($"The least squares prediction at input 2 is {leastSquares.Predict(query)[0]}.");
page.WriteLine($"The ridge prediction at input 2 is {ridge.Predict(query)[0]}.");
