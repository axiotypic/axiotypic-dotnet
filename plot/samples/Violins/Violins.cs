#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;

int[] north = [2, 3, 3, 4, 4, 4, 5, 5, 6, 7, 8, 14];
int[] south = [3, 4, 6, 7, 8, 9, 9, 10, 10, 11, 12, 13];
int[] west = [5, 6, 6];
string[] routes = [.. north.Select(_ => "North"), .. south.Select(_ => "South"), .. west.Select(_ => "West")];
int[] minutes = [.. north, .. south, .. west];

// A wait cannot be negative.
var options = new ViolinOptions { Density = new() { Lower = 0 } };
var panel = Panel.Create(Mark.Violin(routes, minutes, options).WithKey("waits"))
    .WithY(Axis.Linear(new Range<int>(0, 20)).WithTitle("Wait (min)"));
var figure = Figure.Single(panel).WithTitle("Distribution of waiting times by route");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "Violins.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
