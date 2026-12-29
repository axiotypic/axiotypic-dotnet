#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.GaussianProcesses/Axiotypic.MachineLearning.GaussianProcesses.csproj
#:include ../RegressionStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var kernel = Kernels.Constant(variance: 1) + Kernels.Linear(variance: 1);
var plan = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1);
var model = plan.Fit(RegressionStudy.Inputs, RegressionStudy.Targets);

// A new measurement includes the noise as well as the uncertainty about the line.
var latent = model.PredictLatent(RegressionStudy.Query);
var observed = model.PredictObservations(RegressionStudy.Query);
Console.WriteLine($"Mean at 2 = {latent.Mean[0]:G15}");
Console.WriteLine($"Latent variance = {latent.Variance[0]:G15}");
Console.WriteLine($"Observation variance = {observed.Variance[0]:G15}");
