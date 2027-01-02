#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;

int[] east = [0, 1, 2, 3, 4, 5];
int[] north = [2, 4, 1, 3, 5, 2];
int?[] moisture = [12, 18, 25, null, 31, 44];

var points = Mark.Points(Column.Copy(east), Column.Copy(north))
    .WithColorValues(Column.FromNullable(moisture))
    .WithMarkerSize(12)
    .WithKey("samples");
var scale = ColorScale.LowToHigh(new Range<int>(10, 40)).WithTitle("Moisture (%)").WithMissingLabel("Not measured");
var panel = Panel.Create(points)
    .WithX(Axis.Linear().WithTitle("East (m)"))
    .WithY(Axis.Linear().WithTitle("North (m)"))
    .WithColorScale(scale);
var figure = Figure.Single(panel).WithTitle("Soil moisture by position");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "ColoredPoints.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
