#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

double[] values = [0, 1, 1, 2, 4];
double[] edges = [0, 1, 4];
// The bins have different widths. Each bar's area gives its share of the observations.
var layer = Mark.Histogram(values, Bins.Edges(edges), HistogramScale.Density);
var figure = Figure.Single(Panel.Create(layer));

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "Histogram.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
