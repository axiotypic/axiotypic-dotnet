#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../../bayesian/src/Axiotypic.Bayesian/Axiotypic.Bayesian.csproj
#:include Models.cs
#:include Experiment.cs
#:include Results.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using NutsAcceptance;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
if (args is ["summarize", var input, var output])
{
    var rows = Results.Summarize(File.ReadLines(input)).ToArray();
    using var summary = new StreamWriter(File.Open(output, FileMode.CreateNew, FileAccess.Write));
    foreach (var row in rows)
    {
        summary.WriteLine(row);
    }

    Console.WriteLine($"Wrote {rows.Length - 1} summaries to {output}.");
}
else if (args is ["run" or "smoke", var path])
{
    using var fits = new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write)) { AutoFlush = true };
    Experiment.Run(fits, smoke: args[0] == "smoke");
}
else
{
    Console.Error.WriteLine("Use run <fits.csv>, smoke <fits.csv> or summarize <fits.csv> <summary.csv>.");
    return 1;
}

return 0;
