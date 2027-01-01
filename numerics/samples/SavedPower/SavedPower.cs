#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Simulate a study of a new lesson many times, save the results, and ask a new question of the file later.

using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

// Name a file to keep it. If the file is there, the program reads it and simulates nothing.
var path = args.Length > 0 ? args[0] : Path.GetTempFileName();
try
{
    if (new FileInfo(path) is not { Exists: true, Length: > 0 })
    {
        // The second run adds studies to the first. It needs another seed, or it would make the same studies again.
        using var file = File.Create(path);
        StudySimulation.Save(file, [.. Simulate(seed: 11), .. Simulate(seed: 12)],
            [
                new("p", result => result.PValue),
                new("lower", result => result.GetConfidenceInterval().Lower),
                new("upper", result => result.GetConfidenceInterval().Upper),
            ],
            new Dictionary<string, string>
            {
                ["true gain"] = "5 points",
                ["leavers"] = "1 pupil in 10 leaves the new lesson",
                ["analysis"] = "Welch's t-test, if at least 33 pupils stay",
                ["claim"] = "p <= 0.05",
            });
    }

    // From here on, the program needs only the file.
    using var saved = File.OpenRead(path);
    var studies = StudySimulation.Load(saved);
    using var page = new ConsoleContentWriter(Console.Out);
    page.WriteTable(studies.Settings, new("Setting", setting => setting.Key), new("Value", setting => setting.Value));

    // Nobody asked about a narrow interval before the file was saved.
    page.WriteTable(studies.Reports,
        new("In each group", report => report.Size),
        new("Seed", report => report.Seed),
        new("No result", report => report.Failed),
        new("Claim", report => report.GetRate(result => result["p"] <= 0.05)),
        new("Narrow", report => report.GetRate(result => result["upper"] - result["lower"] <= 11)),
        new("Holds the true gain", report => report.GetCoverage(result => (result["lower"], result["upper"]))));
}
finally
{
    if (args.Length == 0)
    {
        File.Delete(path);
    }
}

static IReadOnlyList<StudySimulationReport<TTestResult>> Simulate(ulong seed)
{
    var usual = new NormalDistribution(50, 10);
    var lesson = new NormalDistribution(55, 15);
    return StudySimulation.Run(sizes: [40, 80], replicates: 1000, seed,
        generate: (size, random) =>
        {
            var usualScores = usual.Sample(size, random);
            return new SimulatedStudy<(double[] Usual, double[] Lesson)>(
                (usualScores, lesson.Sample(random.NextBinomial(size, 0.9), random)), Truth: 5);
        },
        analyze: (data, _, _) => data.Lesson.Length >= 33
            ? TTest.TwoSample<double, double>(data.Lesson, data.Usual)
            : throw new InvalidOperationException("Too few pupils stayed in the new lesson."));
}
