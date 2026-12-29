#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

string[] days = ["Mon", "Tue", "Wed"];
var north = Mark.Bars(days, [3, -2, 4]).WithTitle("North");
var south = Mark.Bars(days, [2, -4, -1]).WithTitle("South");
var panel = Panel.Create(north, south).WithBarLayout(BarLayout.Stacked);
var figure = Figure.Single(panel).WithTitle("Change in stock");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "StackedBars.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
