#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

var x = Column.Copy([1]);
var y = Column.FromNullable<double>([null]);
var figure = Figure.Single(Plots.Points(x, y));

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "NoCompleteRows.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
