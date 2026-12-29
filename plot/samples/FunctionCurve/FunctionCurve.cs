#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;
using Axiotypic.Statistics.Distributions;

double[] values = [0.5, 1, 1.5, 1.75, 2, 2.5, 2.75, 3.5];
var bins = Bins.Edges<int>([0, 1, 2, 3, 4]);
var bars = Mark.Histogram(values, bins, HistogramScale.Density).WithTitle("Sample").WithOpacity(0.5);
var model = new TriangularDistribution(0, 2, 4);
var curve = Mark.Function(model.Density, new Range<double>(0, 4), 9).WithKey("model").WithTitle("Model");
var panel = Panel.Create(bars, curve).WithY(Axis.Linear().WithTitle("Density"));
var figure = Figure.Single(panel).WithTitle("Observed and model densities");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "FunctionCurve.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
