#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildGaussianProcesses.fs"
#load "../LearningReferences.fsx"

#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.MachineLearning.GaussianProcesses.dll"

#load "../RegressionStudy.fs"

open System.Globalization
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let kernel = Kernels.Constant(variance = 1.) + Kernels.Linear(variance = 1.)
let plan = GaussianProcessRegressors.Exact(kernel, noiseVariance = 1.)
let model = plan.Fit(RegressionStudy.inputs, RegressionStudy.targets)

// A new measurement includes the noise as well as the uncertainty about the line.
let latent = model.PredictLatent(RegressionStudy.query)
let observed = model.PredictObservations(RegressionStudy.query)
printfn $"Mean at 2 = {latent.Mean[0]:G15}"
printfn $"Latent variance = {latent.Variance[0]:G15}"
printfn $"Observation variance = {observed.Variance[0]:G15}"
