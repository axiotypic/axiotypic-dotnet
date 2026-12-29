#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include ../TreeStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

var rows = TreeStudy.Column(TreeStudy.Inputs);
var first = TreeStudy.FitBoosted(trees: 1).Predict(rows);
var model = TreeStudy.FitBoosted(trees: 2);
var second = model.Predict(rows);

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"The starting value is {model.StartingValue}.");
page.WriteTable(Enumerable.Range(0, first.Length),
    new("Input", i => TreeStudy.Inputs[i]),
    new("After one tree", i => first[i]),
    new("After two trees", i => second[i]));
