#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include ../TreeStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.MachineLearning.Trees;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var model = TreeStudy.FitBoosted(trees: 2);
var reference = TreeStudy.Column(TreeStudy.Inputs);
double[] inputs = [1, 4];
var result = TreeShap.Exact(model, reference, TreeStudy.Column(inputs));

Console.WriteLine($"Reference mean {result.BaseValue:R}");
for (var i = 0; i < inputs.Length; i++)
{
    var change = result.GetValues(i)[0];
    Console.WriteLine($"Input {inputs[i]} contributes {change:+0.00;-0.00;0.00}, prediction {result.Predictions[i]:R}");
}
