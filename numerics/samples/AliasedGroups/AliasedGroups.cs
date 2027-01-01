#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

using var page = new ConsoleContentWriter(Console.Out);

// An intercept and a column for every group. The intercept is the sum of the other two columns.
var design = new DesignMatrixBuilder().Intercept()
    .Continuous("A", [1d, 1, 0, 0, 0])
    .Continuous("B", [0d, 0, 1, 1, 1]).Build();
var spec = new RegressionSpec(design, Response.Gaussian([1d, 3, 4, 6, 8]), Link.Identity);
var fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow();
page.Write(fit);

page.WriteLine($"Column that repeats others: {fit.DesignRank.AliasedColumns[0].DisplayName}");
var single = fit.DesignRank.IsEstimable(Contrast.ForColumn(design.Schema.Columns[1]));
page.WriteLine($"Does the coefficient of A have one value? {single}");

// Group B averages 6 and A averages 2.
var gap = Contrast.Linear(design.Schema, [0, -1, 1], "B - A");
if (fit.DesignRank.IsEstimable(gap))
{
    page.WriteLine($"B less A: {fit.Estimate(gap)[0].Estimate:F2}");
}
