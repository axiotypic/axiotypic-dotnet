#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Models.cs
#:include Experiment.cs
#:include Results.cs
#:include Datasets.cs
#:include Replication.cs
#:include Review.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using NutsAcceptance;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
if (args is ["summarize", var input, var output])
{
    WriteSummary(output, Results.Summarize(File.ReadLines(input)));
}
else if (args is ["review", var datasets, var growth, var report])
{
    WriteSummary(report, Review.Summarize(File.ReadLines(datasets), File.ReadLines(growth)));
}
else if (args is ["run" or "smoke" or "datasets" or "trial" or "growth", var path])
{
    using var fits = new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write)) { AutoFlush = true };
    switch (args[0])
    {
        case "growth":
            Replication.Growth(fits);
            break;
        case "datasets" or "trial":
            Replication.Datasets(fits, smoke: args[0] == "trial");
            break;
        default:
            Experiment.Run(fits, smoke: args[0] == "smoke");
            break;
    }
}
else
{
    Console.Error.WriteLine("Use run|smoke|datasets|trial|growth <fits.csv>, summarize <fits.csv> <summary.csv> " +
        "or review <datasets.csv> <growth.csv> <review.csv>.");
    return 1;
}

return 0;

static void WriteSummary(string path, IEnumerable<string> lines)
{
    var rows = lines.ToArray();
    using var summary = new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write));
    foreach (var row in rows)
    {
        summary.WriteLine(row);
    }

    Console.WriteLine($"Wrote {rows.Length - 1} summaries to {path}.");
}
