#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Growth.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Samples;

using var page = new ConsoleContentWriter(Console.Out);
foreach (var lower in new[] { 2.5, 3.5 })
{
    var averages = new List<(int Batches, ModelAverage Average, MixedPredictions Paths)>();
    for (var batches = 1; batches <= 2; batches++)
    {
        var average = ModelAverage.Predict([Growth.Linear(batches), Growth.Capped(batches, lower)], 65536, 82303);
        var paths = average.Predictions ?? throw new InvalidOperationException(
            $"Check evidence weights. Linear passed = {average.Evidence["linear"].Passed}, " +
            $"capped passed = {average.Evidence["capped"].Passed}.");
        averages.Add((batches, average, paths));
    }

    page.WriteHeading(1, $"Cap prior from {lower:F1} to {lower + 2:F1} cm");
    page.WriteTable(averages,
        new("Batches", row => row.Batches),
        new("P(capped)", row => row.Average.Probabilities?["capped"]) { Format = "F6" },
        new("Linear SE", row => row.Average.Evidence["linear"].LogEvidenceStandardError) { Format = "F6" },
        new("Capped SE", row => row.Average.Evidence["capped"].LogEvidenceStandardError) { Format = "F6" },
        new("Capped paths", row => row.Paths.Models.Count(id => id == "capped")),
        new("Mean week 5", row => row.Paths["height"].Draws(0).Average()) { Format = "F5" },
        new("Mean week 6", row => row.Paths["height"].Draws(1).Average()) { Format = "F5" });

    // One path takes both heights from the same model and the same draw of its parameters.
    page.WriteTable(averages,
        new("Batches", row => row.Batches),
        new("First path", row => row.Paths.Models[0]),
        new("Week 5", row => row.Paths["height"].Draws(0)[0]) { Format = "F5" },
        new("Week 6", row => row.Paths["height"].Draws(1)[0]) { Format = "F5" });
}
