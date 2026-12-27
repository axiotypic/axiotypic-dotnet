#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:include GaussianExamples.cs
#:project ../numerics/src/Axiotypic.Numerics/Axiotypic.Numerics.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Engineering;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var pair = GaussianExamples.TwoCoordinates();
Console.WriteLine($"Mean [{Display(pair.Mean)}], covariance in row order [{Display(pair.Covariance)}]");
Console.WriteLine($"Observation log density {pair.LogDensity:F10}");

var forecast = GaussianExamples.ChangingLevel();
Console.WriteLine($"Levels [{string.Join(", ", forecast.Levels)}], squared errors sum to {forecast.SquaredError}");
Console.WriteLine($"Variances [{string.Join(", ", forecast.Variances)}], total variance {forecast.TotalVariance}");
Console.WriteLine($"First model probability {GaussianExamples.FirstModelProbability():F10}");

var step = 0;
foreach (var (cells, meanVariance) in GaussianExamples.SensorChoices())
{
    Console.WriteLine($"Step {++step}, best cells [{string.Join(", ", cells)}], mean variance {meanVariance:F5}");
}

static string Display(double[] values) =>
    string.Join(", ", values.Select(value => value.ToString("G12", CultureInfo.InvariantCulture)));
