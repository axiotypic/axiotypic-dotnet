#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include ../TreeStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.MachineLearning.Trees;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// The two extra rows teach the tree where to send a missing input.
var inputs = TreeStudy.Column([.. TreeStudy.Inputs, double.NaN, double.NaN]);
double[] targets = [.. TreeStudy.Targets, 10, 10];
var tree = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(inputs, targets);

var predictions = tree.Predict(TreeStudy.Column(1, 2.5, 4, double.NaN));
Console.WriteLine($"Leaves {tree.LeafCount}");
Console.WriteLine($"Input 1 predicts {predictions[0]:R}");
Console.WriteLine($"Input 2.5 predicts {predictions[1]:R}");
Console.WriteLine($"Input 4 predicts {predictions[2]:R}");
Console.WriteLine($"Missing input predicts {predictions[3]:R}");
