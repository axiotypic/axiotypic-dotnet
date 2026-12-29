#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:include GaussianExamples.cs
#:project ../numerics/src/Axiotypic.DataFrames/Axiotypic.DataFrames.csproj
#:project ../numerics/src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Engineering;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["--scores"])
{
    Console.WriteLine(string.Join(',', "step", "cell", "meanVariance"));
    var time = 0;
    foreach (var choice in GaussianExamples.SensorChoices())
    {
        time++;
        for (var i = 0; i < choice.Scores.Length; i++)
        {
            Console.WriteLine($"{time},{i + 1},{choice.Scores[i]:R}");
        }
    }

    return;
}

var pair = GaussianExamples.TwoCoordinates();
Console.WriteLine($"Mean [{Display(pair.Mean)}], covariance in row order [{Display(pair.Covariance)}]");
Console.WriteLine($"Observation log density {pair.LogDensity:F10}");

var large = GaussianExamples.LargePrior();
Console.WriteLine($"Large prior, subtraction {large.Subtraction}, Joseph {large.Joseph}, precision {large.Precision}");
var block = GaussianExamples.CorrelatedPair(3, -1);
var white = GaussianExamples.WhitenedPair();
Console.WriteLine($"Correlated pair, mean {block.Mean}, variance {block.Variance}, log density {block.LogDensity:R}");
Console.WriteLine($"Whitened log density {white.LogDensity:R}, original units {white.LogDensity + white.LogJacobian:R}");

foreach (var query in new[] { 10.1, 15 })
{
    var trend = GaussianExamples.UncertainTrend(query);
    Console.WriteLine($"At {query}, mean {trend.Mean:R}, variance {trend.Variance:R}");
}

var site = GaussianExamples.FourthSite();
Console.WriteLine($"Fourth site, mean {site.Mean:R}, variance {site.Variance:R}");

var forecast = GaussianExamples.ChangingLevel();
Console.WriteLine($"Levels [{string.Join(", ", forecast.Levels)}], squared errors sum to {forecast.SquaredError}");
Console.WriteLine($"Variances [{string.Join(", ", forecast.Variances)}], total variance {forecast.TotalVariance}");
Console.WriteLine($"First model probability {GaussianExamples.FirstModelProbability():F10}");

var step = 0;
foreach (var (cells, meanVariance, _) in GaussianExamples.SensorChoices())
{
    Console.WriteLine($"Step {++step}, best cells [{string.Join(", ", cells)}], mean variance {meanVariance:F5}");
}

static string Display(double[] values) =>
    string.Join(", ", values.Select(value => value.ToString("G12", CultureInfo.InvariantCulture)));
