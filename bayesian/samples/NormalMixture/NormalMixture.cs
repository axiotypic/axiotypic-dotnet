#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include NormalMixtureModel.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

// Both instruments measure a known zero, with standard deviations of 1 and 5.
double[] readings = [0.1, -0.2, 4];
var model = NormalMixtureModel.Build(readings);
var fit = model.Sample(new NutsOptions(279));
var p = fit["p"].Summary();
Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"{fit.Divergences} divergences, R-hat {p.RankNormalizedRHat:F3}"));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Mean precise fraction {p.Mean:F4}"));

// Each mean averages the conditional probability for one reading with the posterior draw weights.
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{"Reading",7}  {"Precise",8}  {"Coarse",8}"));
for (var i = 0; i < readings.Length; i++)
{
    var precise = fit["precise"].Summary(i).Mean;
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{readings[i],7:F1}  {precise:F6}  {1 - precise:F6}"));
}
