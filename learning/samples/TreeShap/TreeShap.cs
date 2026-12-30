#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include ../TreeStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.MachineLearning.Trees;

var model = TreeStudy.FitBoosted(trees: 2);
var reference = TreeStudy.Column(TreeStudy.Inputs);
double[] inputs = [1, 4];
var result = TreeShap.Exact(model, reference, TreeStudy.Column(inputs));

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"The reference mean is {result.BaseValue}.");
page.WriteTable(Enumerable.Range(0, inputs.Length),
    new("Input", i => inputs[i]),
    new("Contribution", i => result.GetValues(i)[0]) { Format = "+0.00;-0.00;0.00" },
    new("Prediction", i => result.Predictions[i]));
