#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildGaussianProcesses.fs"
#load "../LearningReferences.fsx"

#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.MachineLearning.GaussianProcesses.dll"

#load "../RegressionStudy.fs"

open System
open Axiotypic.Content
open Axiotypic.MachineLearning.GaussianProcesses
open Axiotypic.Statistics.GaussianProcesses

let kernel = Kernels.Constant(variance = 1.) + Kernels.Linear(variance = 1.)
let plan = GaussianProcessRegressors.Exact(kernel, noiseVariance = 1.)
let model = plan.Fit(RegressionStudy.inputs, RegressionStudy.targets)

// A new measurement includes the noise as well as the uncertainty about the line.
let latent = model.PredictLatent(RegressionStudy.query)
let observed = model.PredictObservations(RegressionStudy.query)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"The mean at input 2 is {latent.Mean[0]:G15}."
    page.WriteLineFormat $"The latent variance is {latent.Variance[0]:G15}."
    page.WriteLineFormat $"The observation variance is {observed.Variance[0]:G15}."
