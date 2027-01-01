#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;

// The root mean squared error of the line for the points (-1, -1), (0, 1) and (1, 0).
static double Error(double slope, double intercept) =>
    Math.Sqrt(0.5 + (2 * Math.Pow(slope - 0.5, 2) / 3) + (intercept * intercept));

var surface = Plots.Surface(Error, new Range<double>(-2, 3), new Range<double>(-1.5, 1.5), 51, 31)
    .WithX(Axis.Linear().WithTitle("Slope"))
    .WithY(Axis.Linear().WithTitle("Intercept"))
    .WithZ(Axis.Linear(new Range<double>(0, 3)).WithTitle("Error"))
    .WithView(turn: 30, elevation: 30);
var figure = Figure.Single(surface).WithTitle("Error by slope and intercept");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "Surface.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
