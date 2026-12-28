#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

var levels = CategorySet.CreateOrdered(40, 10, 70);
var stage = Column.FromSeries(Series.Create([10, 70, 40], "stage", levels));
var lower = Column.Copy<int>([1, 2, 4]);
var upper = Column.Copy<int>([3, 2, 7]);

var ranges = Mark.RangeX(stage, lower, upper, caps: true).WithKey("limits");
var estimates = Mark.Points(Column.Copy<int>([2, 2, 5]), stage);
var figure = Figure.Single(Panel.Create(ranges, estimates)).WithTitle("Estimates by stage");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "EstimatesAndRanges.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
