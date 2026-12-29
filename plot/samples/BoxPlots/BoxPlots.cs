#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

string[] routes = ["North", "South", "North", "South", "North", "South", "North", "South", "North"];
int[] minutes = [2, 3, 3, 5, 4, 7, 5, 9, 14];
var panel = Plots.BoxPlot(routes, minutes).WithY(Axis.Linear().WithTitle("Wait (min)"));
var figure = Figure.Single(panel).WithTitle("Waiting times by route");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "BoxPlots.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
