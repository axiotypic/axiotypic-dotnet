#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;
using Axiotypic.Statistics.Distributions;

var scores = Mark.QqPlot([1, 0, -1, 0], NormalDistribution.Standard).WithKey("scores");
var panel = Panel.Create(scores)
    .WithX(Axis.Linear(new Range<int>(-2, 2)).WithTitle("Standard normal quantile"))
    .WithY(Axis.Linear(new Range<int>(-2, 2)).WithTitle("Observed score"));
var figure = Figure.Single(panel).WithTitle("Normal quantile comparison");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "QqPlot.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
