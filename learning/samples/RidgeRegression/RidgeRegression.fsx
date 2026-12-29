#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildLearning.fs"
#load "../LearningReferences.fsx"

#load "../RegressionStudy.fs"

open System.Globalization
open Axiotypic.MachineLearning

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let leastSquares = Regressors.OrdinaryLeastSquares().Fit(RegressionStudy.inputs, RegressionStudy.targets)
let ridge = RegressionStudy.fitRidge ()

// Both models take the original input. The pipeline applies its training scale to the new row.
let query = RegressionStudy.query
printfn $"Input scale = {ridge.Standardizer.Scales[0]:R}"
printfn $"Least squares at 2 = {leastSquares.Predict(query)[0]:R}"
printfn $"Ridge at 2 = {ridge.Predict(query)[0]:R}"
