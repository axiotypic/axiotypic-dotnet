#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

var x = Column.Copy<int>([0, 1, 2, 3, 4]);
var lower = Column.FromNullable<int>([1, 2, null, 2, 1]);
var upper = Column.Copy<int>([5, 6, 99, 6, 5]);

var band = Mark.Band(x, lower, upper).WithKey("limits").WithOpacity(0.5);
var line = Mark.Line(x, Column.Copy<int>([3, 4, 5, 4, 3]));
var figure = Figure.Single(Panel.Create(band, line)).WithTitle("Range over time");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "BandWithAMissingBound.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
