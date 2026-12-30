#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot;

var dates = new[]
{
    new DateTimeOffset(2024, 2, 1, 2, 0, 0, TimeSpan.FromHours(2)),
    new DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero),
    new DateTimeOffset(2024, 3, 31, 20, 0, 0, TimeSpan.FromHours(-4)),
};
var layer = Mark.RangeY(dates, [1, 2, 3], [3, 4, 5], caps: false).WithKey("forecast");
var x = Axis.Utc().WithTitle("Date").WithUtcTicks(dates, ["1 Feb 2024", "1 Mar 2024", "1 Apr 2024"]);
var panel = Panel.Create(layer).WithX(x);
var figure = Figure.Single(panel);

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "UtcAxis.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
