#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

double[] east = [0.4, 1.2, 2.9, 3.6, 4.1, 5.5, 6.2, 7.4, 8.3, 9.1, 9.6];
double[] north = [1.1, 3.8, 2.2, 4.9, 0.7, 3.1, 1.6, 4.2, 2.6, 0.9, 3.7];
// The sixth stop has no name.
string?[] names =
    ["Ashby", "Brook", "Castle Hill", "Dale", "Elm Row", null, "Ford", "Grange", "Heath", "Inn", "Junction"];
var panel = Plots.Points(east, north)
    .Add(Mark.Text(east, north, names).WithKey("names"))
    .WithX(Axis.Linear().WithTitle("East (km)"))
    .WithY(Axis.Linear().WithTitle("North (km)").WithMargin(0.1));
var figure = Figure.Single(panel).WithTitle("Stops on a walk");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "NamedPoints.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
