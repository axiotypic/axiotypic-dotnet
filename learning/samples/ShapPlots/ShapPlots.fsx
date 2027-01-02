#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildPlot.fs"
#load "../References.fsx"

#r "Axiotypic.MachineLearning.Explainability.Plot.dll"
#r "Axiotypic.Plot.dll"
#r "Axiotypic.Drawing.dll"

#load "../AgeAndGroup.fs"

open System.IO
open Axiotypic.MachineLearning.Explainability.Plot
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

let fit = GeneralizedLinearModel.FitBinomial(AgeAndGroup.spec, tolerance = 1e-13).GetFitOrThrow()
let result = FormulaShap.Exact(fit, AgeAndGroup.reference, AgeAndGroup.queries, PredictionScale.Probability)
let plots = ShapPlot.FromFormula(result, "Training rows")
let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/learning")

let save name (chart: ShapChart) =
    use file = File.Create(Path.Combine(directory.FullName, name))
    chart.Layout().WriteSvg(file)
    printfn "%s" name

// Explain the first prediction on its own, then compare the two rows on the same scale.
save "waterfall.svg" (plots.CreateWaterfall 0)
save "distribution.svg" (plots.CreateDistribution())
