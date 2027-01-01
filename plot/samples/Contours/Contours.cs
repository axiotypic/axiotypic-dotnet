#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

(double X, double Y)[] observations = [(-1, -1), (0, 1), (1, 0)];

// The root mean squared error of a line.
double Error(double slope, double intercept) =>
    Math.Sqrt(observations.Average(point => Square(point.Y - intercept - (slope * point.X))));
static double Square(double value) => value * value;

var errors = Mark.Contours(Error, new(-2, 3), new(-2, 2), 41, 33, [1, 1.5, 2, 2.5]).WithKey("error").WithTitle("Error");
var panel = Panel.Create(errors)
    .WithX(Axis.Linear().WithTitle("Slope"))
    .WithY(Axis.Linear().WithTitle("Intercept"));
var figure = Figure.Single(panel).WithTitle("Error of a line by slope and intercept");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "Contours.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
