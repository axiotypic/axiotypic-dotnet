#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

string[] days = ["Mon", "Tue", "Wed"];
var morning = Mark.Bars(days, [4, 2, 6]).WithTitle("Morning");
var evening = Mark.Bars(days, [3, 5, 2]).WithTitle("Evening");
var panel = Panel.Create(morning, evening).WithBarLayout(BarLayout.Grouped);
var figure = Figure.Single(panel).WithTitle("Orders by shift");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "GroupedBars.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
