#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include ../TreeStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.MachineLearning.Trees;

// The two extra rows teach the tree where to send a missing input.
var inputs = TreeStudy.Column([.. TreeStudy.Inputs, double.NaN, double.NaN]);
double[] targets = [.. TreeStudy.Targets, 10, 10];
var tree = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(inputs, targets);

double[] queries = [1, 2.5, 4, double.NaN];
var predictions = tree.Predict(TreeStudy.Column(queries));

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"The tree has {tree.LeafCount} leaves.");
page.WriteTable(queries.Zip(predictions),
    new("Input", row => row.First),
    new("Prediction", row => row.Second));
