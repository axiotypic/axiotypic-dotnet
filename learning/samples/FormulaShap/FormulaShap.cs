#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Modeling/Axiotypic.MachineLearning.Modeling.csproj
#:include ../AgeAndGroup.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

var fit = GeneralizedLinearModel.FitBinomial(AgeAndGroup.Spec, tolerance: 1e-13).GetFitOrThrow();
var result = FormulaShap.Exact(fit, AgeAndGroup.Reference, AgeAndGroup.Queries, PredictionScale.Probability);

// The reference mean plus the two contributions gives the prediction for each row.
var ages = AgeAndGroup.Queries.Column(Col.Named<double>("age"));
var groups = AgeAndGroup.Queries.Column(Col.Named<string>("group"));
using var page = new ConsoleContentWriter(Console.Out);
for (var row = 0; row < result.Predictions.Length; row++)
{
    page.WriteHeading(1, $"Age {ages[row]}, group {groups[row]}");
    page.WriteLine($"The reference mean is {100 * result.BaseValues[row]:F2}%.");
    page.WriteLine($"The prediction is {100 * result.Predictions[row]:F2}%.");
    page.WriteTable(Enumerable.Range(0, result.InputNames.Length),
        new("Input", i => result.InputNames[i]),
        new("Contribution (percentage points)", i => 100 * result.GetValues(row)[i]) { Format = "+0.00;-0.00;0.00" });
}

page.WriteHeading(1, "Both predictions");
page.Write(result);
