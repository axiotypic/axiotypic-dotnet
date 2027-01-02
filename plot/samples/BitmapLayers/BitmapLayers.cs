#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot.Raster/Axiotypic.Plot.Raster.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Plot.Raster;

const int count = 20_000;
var dose = new double[count];
var morning = new double[count];
var evening = new double[count];
for (var i = 0; i < count; i++)
{
    dose[i] = 10.0 * i / (count - 1);
    morning[i] = (2 * dose[i]) + Math.Sin(i);
    evening[i] = (2 * dose[i]) + (1 + Math.Cos(2.0 * i));
}

var panel = Panel.Create(
        Mark.Points(dose, morning).WithKey("morning").WithColor(Colors.SteelBlue).WithOpacity(0.05),
        Mark.RuleY(10.0).WithKey("limit").WithLineWidth(3),
        Mark.Points(dose, evening).WithKey("evening").WithColor(Colors.Maroon).WithOpacity(0.05))
    .WithX(Axis.Linear().WithTitle("Dose"))
    .WithY(Axis.Linear().WithTitle("Response"));
var figure = Figure.Single(panel).WithTitle("Response by dose");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "BitmapLayers.svg");
using var output = File.Create(path);

// A logical inch has 96 units, so this gives 300 pixels per inch.
figure.WriteSvg(output, ["morning", "evening"], scale: 300.0 / 96);
Console.WriteLine(figure);
Console.WriteLine(path);
