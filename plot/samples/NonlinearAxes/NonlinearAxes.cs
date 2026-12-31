#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;

var limits = Mark.RangeY([1, 10, 100], [0, 1, 4], [1, 4, 9], caps: false).WithKey("limits");
var panel = Panel.Create(limits)
    .WithX(Axis.Log10().WithTitle("Dose (mg)").WithGridLines())
    .WithY(Axis.SquareRoot(new Range<int>(0, 9)).WithTitle("Count").WithGridLines());
var figure = Figure.Single(panel);

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "NonlinearAxes.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
