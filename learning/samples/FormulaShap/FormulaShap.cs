#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Modeling/Axiotypic.MachineLearning.Modeling.csproj
#:include ../AgeAndGroup.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var fit = GeneralizedLinearModel.FitBinomial(AgeAndGroup.Spec, tolerance: 1e-13).GetFitOrThrow();
var result = FormulaShap.Exact(fit, AgeAndGroup.Reference, AgeAndGroup.Queries, PredictionScale.Probability);

// The reference mean plus the two contributions gives the prediction for each row.
var ages = AgeAndGroup.Queries.Column(Col.Named<double>("age"));
var groups = AgeAndGroup.Queries.Column(Col.Named<string>("group"));
for (var row = 0; row < result.Predictions.Length; row++)
{
    Console.WriteLine($"Age {ages[row]}, group {groups[row]}");
    Console.WriteLine($"Reference mean {100 * result.BaseValues[row]:F2}%");
    var changes = result.GetValues(row);
    for (var i = 0; i < changes.Length; i++)
    {
        Console.WriteLine($"{result.InputNames[i]} {100 * changes[i]:+0.00;-0.00;0.00} percentage points");
    }

    Console.WriteLine($"Prediction {100 * result.Predictions[row]:F2}%");
}

Console.Write(result);
