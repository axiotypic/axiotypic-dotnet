#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

var east = Column.Copy([0.0, 3, 11]);
var north = Column.Copy([0.0, 4, -2]);
var panel = Plots.Line(east, north)
    .Add(Mark.Points(east, north))
    .WithX(Axis.Linear().WithTitle("East (km)"))
    .WithY(Axis.Linear().WithTitle("North (km)"))
    .WithEqualUnits();
var figure = Figure.Single(panel).WithTitle("Two legs of a route");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "EqualUnits.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
