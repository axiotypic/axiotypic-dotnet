#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

static Panel Residuals(int[] x, int[] y, int[] errors)
{
    var points = Mark.Points(x, y).WithColorValues(errors).WithMarkerSize(12).WithKey("residuals");
    return Panel.Create(points);
}

var first = Residuals([1, 2, 3], [1, 3, 2], [-10, 0, 10])
    .WithColorScale(ColorScale.Around(0).WithTitle("Residual (mm)"));
var second = Residuals([1, 3], [2, 1], [0, 10]);
var figure = Figure.Grid(1, 2, first, second).WithSharedColorScale();

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "SharedColors.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
