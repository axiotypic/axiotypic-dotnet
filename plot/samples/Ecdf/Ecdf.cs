#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;

var layer = Mark.Ecdf([4, 1, 2, 2, 4, 4]).WithKey("readings").WithTitle("Readings");
var panel = Panel.Create(layer)
    .WithX(Axis.Linear(new Range<int>(0, 5)).WithTitle("Value"))
    .WithY(Axis.Linear().WithTitle("Cumulative probability").WithTickFormat(TickFormat.Percent(0)));
var figure = Figure.Single(panel).WithTitle("Observed values");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "Ecdf.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
