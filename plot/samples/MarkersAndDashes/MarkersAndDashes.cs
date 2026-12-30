#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

var day = Column.Copy([1, 2, 3]);
var output = Column.Copy([11, 15, 14]);
var tolerance = Mark.Rectangles([1], [3], [10], [14])
    .WithTitle("Tolerance")
    .WithOpacity(0.3)
    .WithFillPattern(FillPattern.HorizontalLines);
var planned = Mark.Line(day, Column.Copy([10, 12, 14]))
    .WithTitle("Planned")
    .WithDashes(LineDashes.LongDashed);
var measured = Mark.Line(day, output)
    .WithTitle("Measured")
    .WithDashes(LineDashes.Solid);
var readings = Mark.Points(day, output)
    .WithTitle("Measured")
    .WithMarker(MarkerShape.Diamond)
    .WithMarkerSize(10);

var figure = Figure.Single(Panel.Create(tolerance, planned, measured, readings));

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "MarkersAndDashes.svg");
using var file = File.Create(path);
figure.WriteSvg(file);
Console.WriteLine(figure);
Console.WriteLine(path);
