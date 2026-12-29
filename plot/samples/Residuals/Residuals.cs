#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

var panel = Plots.Residuals([1, 3, 21], [9, -10, 1]);
var figure = Figure.Single(panel).WithTitle("Residuals against fitted values");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "Residuals.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
