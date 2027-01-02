#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Plot/Axiotypic.Plot.csproj
#:project ../../../numerics/src/Axiotypic.Statistics.Categorical/Axiotypic.Statistics.Categorical.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;
using Axiotypic.Statistics.Categorical;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling.Tables;

// Defects on four machines over five days. The last axis varies fastest.
string[] machines = ["A", "B", "C", "D"];
string[] days = ["Mon", "Tue", "Wed", "Thu", "Fri"];
var machine = TableAxis.Create("machine", machines);
var day = TableAxis.Create("day", days);
long[] counts =
[
    19, 24, 17, 22, 21,
    14, 18, 15, 20, 12,
    25, 23, 28, 21, 43,
    16, 13, 19, 17, 15,
];
var table = CountTable.Create([machine, day], counts);

// Fit an effect of each machine and each day, with no interaction.
var terms = GeneratorSet.Maximal(Generator.Of(machine), Generator.Of(day));
var result = LogLinear.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.Poisson));
if (result is not TableFitResult.Regular regular)
    throw new InvalidOperationException("The table has no regular fit.");

var residuals = TableDiagnostics.From(regular.Fit).Series.Select(cell => cell.AdjustedResidual).ToArray();
var cells = Mark.QqPlot(residuals, NormalDistribution.Standard).WithKey("cells");

// Each rank keeps the index of its cell. Name the cells whose residual is beyond 2.
var ranks = Figure.Single(Panel.Create(cells)).Prepare().GetTable("cells");
var observed = ranks.Values<double>("observed");
var names = new string?[observed.Length];
for (var rank = 0; rank < names.Length; rank++)
{
    var levels = table.GetCoordinates(ranks.SourceRows[rank][0]);
    names[rank] = Math.Abs(observed[rank]) > 2 ? $"{machines[levels[0]]}, {days[levels[1]]}" : null;
}

var labels = Mark.Text([.. ranks.Values<double>("theoretical")], [.. observed], names)
    .WithTextPlacement(TextPlacement.Left, 6).WithKey("names");
var equal = Mark.Line([-3, 3], [-3, 3]).WithKey("equal").WithDashes(LineDashes.Dashed).WithOpacity(0.5);
var panel = Panel.Create(equal, cells, labels)
    .WithX(Axis.Linear(new Range<int>(-3, 3)).WithTitle("Standard normal quantile"))
    .WithY(Axis.Linear(new Range<int>(-3, 3)).WithTitle("Adjusted residual"));
var figure = Figure.Single(panel).WithTitle("Residuals of defects by machine and day");

var directory = Directory.CreateDirectory(args.FirstOrDefault() ?? "artifacts/plots");
var path = Path.Combine(directory.FullName, "ResidualQuantiles.svg");
using var output = File.Create(path);
figure.WriteSvg(output);
Console.WriteLine(figure);
Console.WriteLine(path);
