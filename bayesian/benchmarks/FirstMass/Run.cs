#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../../test/Axiotypic.Statistics.Bayesian.Tests/PublishedRadon.cs
#:include ../NutsComparison/Targets.cs
#:include ../NutsComparison/Scoring.cs
#:include ../NutsComparison/Counter.cs
#:include ../ManyGroups/Models.cs
#:include Case.cs
#:include Fit.cs
#:include Report.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Axiotypic.Statistics.Bayesian.FirstMass;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// The decision on made-up results, then the tables of the recorded ones.
if (args is ["check"])
{
    var correct = Report.DecidesCorrectly();
    Console.WriteLine($"The decision on made-up results is right: {correct}");
    return correct ? 0 : 1;
}

if (args is ["report", var file])
{
    var plan = Case.Names.ToDictionary(name => name, name => Case.Create(name) is var item ? (item.Pairs, item.Draws, item.Known?.Quantities ?? []) : default);
    new Report([.. File.ReadLines(file).Skip(1).Select(Row.Parse)], name => plan[name]).Write(Console.Out);
    return 0;
}

// Without more arguments this is the main run of the README. Name one or more models, with commas between them, to run only a
// part of it. Two more numbers give the first and the last seed. A run adds to its file, so a stopped one can continue.
if (args is ["run", var output, .. var rest] && rest.Length is 0 or 1 or 3)
{
    if (!File.Exists(output))
    {
        File.WriteAllText(output, Row.Header + "\n");
    }

    HashSet<(string, string, ulong)> done = [.. File.ReadLines(output).Skip(1).Select(Row.Parse).Select(row => (row.Case, row.Arm, row.Seed))];
    var cases = (rest.Length == 0 ? Case.Names : rest[0].Split(',')).Select(Case.Create);
    var first = rest.Length == 3 ? int.Parse(rest[1], CultureInfo.InvariantCulture) : 1;
    var tasks = cases.SelectMany(item => Enumerable.Range(first, rest.Length == 3 ? int.Parse(rest[2], CultureInfo.InvariantCulture) - first + 1 : item.Pairs)
        .SelectMany(seed => new[] { Fit.Equal, Fit.Gradient }.Select(arm => (Item: item, Arm: arm, Seed: (ulong)seed))))
        .Where(task => !done.Contains((task.Item.Name, task.Arm, task.Seed))).ToArray();
    var gate = new Lock();

    // Each fit runs on one thread, so the results do not depend on the number of processors. Fits differ in length, so each
    // thread takes one at a time.
    Parallel.ForEach(Partitioner.Create(tasks, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, task =>
    {
        var clock = Stopwatch.GetTimestamp();
        var row = Fit.Run(task.Item, task.Arm, task.Seed);
        lock (gate)
        {
            File.AppendAllText(output, row + "\n");
            if (task.Item.Shared.Length > 0)
            {
                Console.WriteLine($"{row.Case} {row.Arm} {row.Seed}: {Stopwatch.GetElapsedTime(clock).TotalSeconds:F0} s, {row.Warmup} + {row.Steps} gradients, ESS {row.Bulk:F0} {row.Failed}");
            }
        }
    });
    return 0;
}

Console.Error.WriteLine("""
    Usage: Run.cs check
           Run.cs report <results.csv>
           Run.cs run <results.csv> [<model>,... [<first seed> <last seed>]]
    """);
return 2;
