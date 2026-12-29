#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

int[] x = [0, 1, 2, 3];
var interval = new BandInterval(IntervalKind.MeanConfidence, 0.95, IntervalCoverage.Pointwise);
var band = Mark.Band(x, [0, 3, 4, 5], [4, 5, 6, 9], interval).WithKey("limits").WithOpacity(0.3);
var line = Mark.Line(Column.Copy(x), Column.Copy<int>([2, 4, 5, 7]));
var figure = Figure.Single(Panel.Create(band, line)).WithTitle("Mean response with pointwise confidence limits");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "UncertaintyBand.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
