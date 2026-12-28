#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

var x = Column.Copy([1, 2, 3]);
// The mask marks the middle reading as missing. Its stored value is ignored.
var readings = Column.Copy([3.0, 0, 5], [true, false, true]);
var figure = Figure.Single(Plots.Line(x, readings));

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "MaskAndOption.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
