#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

// Keep stage 10 between 40 and 70 even though nobody chose it.
var stages = CategorySet.CreateOrdered(40, 10, 70);
var answers = Series.Create([70, 40, 70], "stage", stages);
var figure = Figure.Single(Plots.Counts(answers)).WithTitle("Responses by stage");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "OrderedCounts.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
