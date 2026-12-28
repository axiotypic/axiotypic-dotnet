#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Plot;
using Axiotypic.Plot.Svg;

var frame = new DataFrame([new Series<double>([2, 4]).WithName("dose")]);
var dose = Source.FromFrame(frame).Column<double>("dose");

// A stride of two selects 3 and 5 from the four values.
var view = new ReadOnlyTensorSpan<double>([3, 7, 5, 9], [2], [2]);
var figure = Figure.Single(Plots.Points(dose, Column.FromTensor(view)));

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "FrameAndTensor.svg");
using var output = File.Create(path);
PlotSvg.Write(figure, output);
Console.WriteLine(path);
