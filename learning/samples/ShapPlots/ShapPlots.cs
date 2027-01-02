#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Explainability.Plot/Axiotypic.MachineLearning.Explainability.Plot.csproj
#:include ../AgeAndGroup.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.MachineLearning.Explainability.Plot;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

var fit = GeneralizedLinearModel.FitBinomial(AgeAndGroup.Spec, tolerance: 1e-13).GetFitOrThrow();
var result = FormulaShap.Exact(fit, AgeAndGroup.Reference, AgeAndGroup.Queries, PredictionScale.Probability);
var plots = ShapPlot.FromFormula(result, "Training rows");

// Explain the first prediction on its own, then compare the two rows on the same scale.
var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/learning");
Save("waterfall.svg", plots.CreateWaterfall(0));
Save("distribution.svg", plots.CreateDistribution());

void Save(string name, ShapChart chart)
{
    using var file = File.Create(Path.Combine(directory.FullName, name));
    chart.Layout().WriteSvg(file);
    Console.WriteLine(name);
}
