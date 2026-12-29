#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include ../TreeStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var rows = TreeStudy.Column(TreeStudy.Inputs);
var first = TreeStudy.FitBoosted(trees: 1).Predict(rows);
var model = TreeStudy.FitBoosted(trees: 2);
var second = model.Predict(rows);

Console.WriteLine($"Starting value {model.StartingValue:R}");
for (var i = 0; i < first.Length; i++)
{
    Console.WriteLine($"Input {TreeStudy.Inputs[i]} after one tree {first[i]:R}, after two trees {second[i]:R}");
}
