#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

(double X, double Y)[] rows = [(1, 3), (double.NaN, 40), (50, double.NaN), (4, 6)];
var panel = Plots.Points(rows, row => row.X, row => row.Y);
var figure = Figure.Single(panel);

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "RecordSelectorsKeepOnlyCompletePairs.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
