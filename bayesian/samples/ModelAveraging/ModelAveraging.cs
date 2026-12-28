#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Growth.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
foreach (var lower in new[] { 2.5, 3.5 })
{
    for (var batches = 1; batches <= 2; batches++)
    {
        var average = ModelAverage.Predict([Growth.Linear(batches), Growth.Capped(batches, lower)], 65536, 82303);
        var linear = average.Evidence["linear"];
        var capped = average.Evidence["capped"];
        var paths = average.Predictions ?? throw new InvalidOperationException(
            $"Check evidence weights. Linear passed = {linear.Passed}, capped passed = {capped.Passed}.");
        var probability = average.Probabilities!["capped"];
        var week5 = paths["height"].Draws();
        var week6 = paths["height"].Draws(1);
        var count = paths.Models.Count(id => id == "capped");
        Console.WriteLine($"{lower:F1} | {batches} | {probability:F6} | {linear.LogEvidenceStandardError:F6} | " +
            $"{capped.LogEvidenceStandardError:F6} | {count} | {week5.Average():F5} | {week6.Average():F5} | " +
            $"{paths.Models[0]} | {week5[0]:F5} | {week6[0]:F5}");
    }
}
