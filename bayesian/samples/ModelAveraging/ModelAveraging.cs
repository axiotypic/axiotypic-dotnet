#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Growth.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine("Each batch adds two weeks of data. SE is the Monte Carlo standard error of the log evidence.");
page.WriteLine("Heights are in cm. The last three columns describe the first predicted path.");
foreach (var lower in new[] { 2.5, 3.5 })
{
    page.WriteHeading(1, $"Cap prior from {lower:F1} to {lower + 2:F1} cm");
    var rows = Enumerable.Range(1, 2).Select(batches =>
    {
        var average = ModelAverage.Predict([Growth.Linear(batches), Growth.Capped(batches, lower)], 65536, 82303);
        var linear = average.Evidence["linear"];
        var capped = average.Evidence["capped"];
        var paths = average.Predictions ?? throw new InvalidOperationException(
            $"Check evidence weights. Linear passed = {linear.Passed}, capped passed = {capped.Passed}.");
        var week5 = paths["height"].Draws();
        var week6 = paths["height"].Draws(1);
        return new
        {
            Batches = batches,
            Probability = average.Probabilities!["capped"],
            LinearError = linear.LogEvidenceStandardError,
            CappedError = capped.LogEvidenceStandardError,
            CappedPaths = paths.Models.Count(id => id == "capped"),
            Mean5 = week5.Average(),
            Mean6 = week6.Average(),
            FirstModel = paths.Models[0],
            First5 = week5[0],
            First6 = week6[0],
        };
    });
    page.WriteTable(rows,
        new("Batches", row => row.Batches),
        new("P(capped)", row => row.Probability) { Format = "F6" },
        new("Linear SE", row => row.LinearError) { Format = "F6" },
        new("Capped SE", row => row.CappedError) { Format = "F6" },
        new("Capped paths", row => row.CappedPaths),
        new("Mean week 5", row => row.Mean5) { Format = "F5" },
        new("Mean week 6", row => row.Mean6) { Format = "F5" },
        new("First model", row => row.FirstModel),
        new("First week 5", row => row.First5) { Format = "F5" },
        new("First week 6", row => row.First6) { Format = "F5" });
}
