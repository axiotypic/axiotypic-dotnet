#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

string[] regions = ["West", "East"];
var bars = Mark.Bars(regions, [2, 3]).WithTitle("Sales");
var points = Mark.Points(Column.Copy(regions), Column.Copy([1, 2])).WithTitle("Sales");
var panel = Panel.Create(bars, points).WithX(Axis.Category());
var figure = Figure.Single(panel).WithTheme(PlotTheme.Dark).WithDescription("Sales by region");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "SharedLegend.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
