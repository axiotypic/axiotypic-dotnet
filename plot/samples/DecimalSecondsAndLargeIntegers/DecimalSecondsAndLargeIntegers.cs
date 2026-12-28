#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

// Converting either pair to double would make its two values equal.
const long first = 1L << 53;
long[] ids = [first, first + 1];
decimal[] seconds = [1m, 1.0000000000000001m];

var panel = Plots.Line(ids, seconds).WithX(Axis.Linear().Reverse());
var figure = Figure.Single(panel);

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "DecimalSecondsAndLargeIntegers.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
