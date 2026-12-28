#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

var day = Column.Copy([1, 2, 3]);
var simulated = Mark.Line(day, Column.Copy([2, 4, 3]))
    .WithTitle("Simulated")
    .WithColor(new(0, 114, 178, 255))
    .WithOpacity(0.5)
    .WithLineWidth(1);
var observed = Mark.Line(day, Column.Copy([1, 3, 5]))
    .WithTitle("Observed")
    .WithColor(new(180, 60, 0, 255))
    .WithLineWidth(3);

var figure = Figure.Single(Panel.Create(simulated, observed));

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "StyledLines.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
