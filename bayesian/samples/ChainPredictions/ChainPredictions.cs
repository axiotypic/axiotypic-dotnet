#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian.Plot/Axiotypic.Statistics.Bayesian.Plot.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;

// The tests stage the fixed two-chain record beside the program.
var path = Path.Combine(AppContext.BaseDirectory, "shifted.json");
if (!File.Exists(path))
{
    var source = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
    path = Path.Combine(source, "../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/netmc/shifted.json");
}

using var input = File.OpenRead(path);
var fit = ImportedPosterior.FromNetMC(input, PhiloxStreams.Scheme);
var batch = fit.BeginUpdate();
batch.Outcome("next", new Normal(2 * batch.Fitted("level") + 1, 1), 1);
var next = batch.PredictExpectedResponse(fit).Quantities.Single();
var trace = fit.Trace(next);

// The table and the check are available without the plotting project.
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"Expected response {trace.Quantity.Name} at each retained transition");
page.WriteTable(trace.Rows,
    new("Chain", row => row.Chain),
    new("Retained draw", row => row.Draw),
    new("Expected response", row => row.Value),
    new("Diverged", row => row.Diverged ? "yes" : "no"),
    new("Energy", row => row.Energy ?? (object)"unavailable"),
    new("Termination", row => row.Termination ?? (object)"unavailable"));
page.Write(trace.Check);

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
using var output = File.Create(Path.Combine(directory.FullName, "ChainPredictions.svg"));
var style = Figure.CreateDefaultTextStyle(14);
var layout = BayesPlots.Trace(trace).Layout(new SizeD(800, 560), style, CultureInfo.InvariantCulture);
layout.WriteSvg(output);
