#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Plot;

string[] terms = ["Autumn", "Spring", "Summer"];
string[] schools = ["Ash Road", "Bridge", "Castle"];

// A row for each school and a column for each term. NaN marks a term without a test.
double[] change = [-1, -0.25, 0.5, 0, double.NaN, 0.75, 0.25, 0.5, 1];
var heatMap = Mark.HeatMap(terms, schools, new ReadOnlyTensorSpan<double>(change, [3, 3])).WithCellLabels().WithKey("change");
var scale = ColorScale.Around(0.0).WithTitle("Change in score").WithMissingLabel("No test");
var panel = Panel.Create(heatMap)
    .WithX(Axis.Category().WithTitle("Term"))
    .WithY(Axis.Category().WithTitle("School"))
    .WithColorScale(scale);
var figure = Figure.Single(panel).WithTitle("Change in reading score by school and term");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "HeatMap.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
