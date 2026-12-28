#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

var height = Panel.Create(Mark.RangeY([1, 2], [10, 20], [15, 25], caps: false).WithKey("limits"))
    .WithY(Axis.Linear().WithTitle("Height (cm)"));
var mass = Panel.Create(Mark.RangeY([1, 2], [3, 4], [5, 6], caps: false).WithKey("limits"))
    .WithY(Axis.Linear().WithTitle("Mass (g)"));
var time = Plots.Line([1, 2], [7, 9]).WithY(Axis.Linear().WithTitle("Time (s)"));

var figure = Figure.Grid(2, 2, height, mass, null, time).WithTitle("Measurements");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "IndependentPanels.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
