#!/usr/bin/env -S dotnet --
#:include ../*.cs
#:include WeeklyRun.cs
#:property IsPackable=false
#:property PublishAot=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Benchmarking.Weekly;

const string Usage = """
    Weekly.cs baseline <artifacts.json> <runs.json> <run>
        Chooses the commit that a weekly run compares with. The files are the answers of GitHub to a request for the
        artifacts with the name of the marker and to one for the scheduled runs of the workflow. The last argument is
        the id of this run. Prints the lines baseline=, origin= and changed= for the workflow.
    Weekly.cs summary <directory> <runners> <suites>
        Writes what each job found, from the tables below the directory. The runners and suites are JSON arrays. Exits
        with 1 when a job broke before it finished its table.
    """;

switch (args)
{
    case ["baseline", var artifacts, var runs, var run]:
        var baseline = WeeklyRun.ChooseBaseline(JsonElement.Parse(File.ReadAllText(artifacts)),
            JsonElement.Parse(File.ReadAllText(runs)), long.Parse(run, CultureInfo.InvariantCulture), Environment.CurrentDirectory);
        Console.WriteLine($"baseline={baseline.Commit}");
        Console.WriteLine($"origin={baseline.Origin}");
        Console.WriteLine($"changed={JsonSerializer.Serialize(baseline.LibraryChanged)}");
        return 0;
    case ["summary", var directory, var runners, var suites]:
        return WeeklyRun.WriteSummary(directory, JsonSerializer.Deserialize<string[]>(runners)!,
            JsonSerializer.Deserialize<string[]>(suites)!, Console.Out) ? 0 : 1;
    default:
        Console.Error.WriteLine(Usage);
        return 2;
}
