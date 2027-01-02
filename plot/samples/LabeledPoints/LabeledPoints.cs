#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Plot;

int[] number = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
decimal[] energy = [13.60m, 24.59m, 5.39m, 9.32m, 8.30m, 11.26m, 14.53m, 13.62m, 17.42m, 21.56m, 5.14m, 7.65m];
string[] symbols = ["H", "He", "Li", "Be", "B", "C", "N", "O", "F", "Ne", "Na", "Mg"];

var panel = Plots.Points(number, energy)
    .Add(Mark.Text(number, energy, symbols).WithTextPlacement(TextPlacement.Above, 12)
        .WithTextConnector(TextConnector.Arrow).WithKey("symbols"))
    .WithX(Axis.Linear().WithTitle("Atomic number"))
    .WithY(Axis.Linear().WithTitle("First ionization energy (eV)"));
var figure = Figure.Single(panel).WithTitle("Energy to remove an electron");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "LabeledPoints.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);

var table = figure.Prepare().GetTable("symbols");
var (x, y, label) = (table.Values<int>("x"), table.Values<decimal>("y"), table.Values<string>("label"));
Console.WriteLine($"{table.Names[0],2} {table.Names[1],5} {table.Names[2]}");
for (var i = 0; i < label.Length; i++)
{
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{x[i],2} {y[i],5} {label[i]}"));
}

Console.WriteLine(path);
