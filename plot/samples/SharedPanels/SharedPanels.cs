#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

static Panel Sensor(int[] x, int[] y)
{
    var line = Mark.Line(Column.Copy(x), Column.Copy(y)).WithKey("sensor").WithTitle("Temperature");
    return Panel.Create(line);
}

var first = Sensor([0, 2], [12, 16]);
var second = Sensor([1, 4], [10, 18]);
var figure = Figure.Grid(1, 2, first, second)
    .WithSharedX(AxisSharing.Grid)
    .WithSharedY(AxisSharing.Row)
    .WithSharedLegend();

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "SharedPanels.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
