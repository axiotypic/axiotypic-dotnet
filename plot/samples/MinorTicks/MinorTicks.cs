#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;

var dose = Axis.Log10(new Range<int>(1, 100)).WithTitle("Dose (mg)")
    .WithMinorTicks([2, 5, 20, 50]).WithGridLines().WithMinorGridLines();
var response = Axis.Linear(new Range<int>(0, 50)).WithTitle("Response (%)")
    .WithMinorTicks([5, 15, 25, 35, 45]).WithGridLines();
var panel = Plots.Points([2, 20, 50], [12, 31, 46]).WithX(dose).WithY(response);
var figure = Figure.Single(panel).WithTitle("Response by dose");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "MinorTicks.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
