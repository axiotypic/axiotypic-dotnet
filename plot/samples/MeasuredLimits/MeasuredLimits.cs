#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

var panel = Plots.Line([0.0, 1], [1.0, 3])
    .WithX(Axis.Linear().WithTitle("Time (s)"))
    .WithY(Axis.Linear(new Range<double>(0, 4)).WithTitle("Distance (m)"));
var figure = Figure.Single(panel);

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "MeasuredLimits.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
