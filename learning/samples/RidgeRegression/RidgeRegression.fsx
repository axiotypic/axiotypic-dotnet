#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildLearning.fs"
#load "../LearningReferences.fsx"

#load "../RegressionStudy.fs"

open System
open Axiotypic.Content
open Axiotypic.MachineLearning

let leastSquares = Regressors.OrdinaryLeastSquares().Fit(RegressionStudy.inputs, RegressionStudy.targets)
let ridge = RegressionStudy.fitRidge ()

// Both models take the original input. The pipeline applies its training scale to the new row.
let query = RegressionStudy.query

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"The input scale is {ridge.Standardizer.Scales[0]}."
    page.WriteLineFormat $"The least squares prediction at input 2 is {leastSquares.Predict(query)[0]}."
    page.WriteLineFormat $"The ridge prediction at input 2 is {ridge.Predict(query)[0]}."
