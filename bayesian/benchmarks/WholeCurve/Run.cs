#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Problem.cs
#:include Fit.cs
#:include Report.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.WholeCurve;

// The decision on made-up results, then the density of the two forms of each model.
if (args is ["check"])
{
    var passed = Report.DecidesCorrectly();
    Console.WriteLine($"The decision on made-up results is right: {passed}");
    foreach (var name in Problem.Names)
    {
        var difference = Fit.LargestDifference(name, seed: 1);
        passed &= difference <= Report.DensityTolerance;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: the log densities differ by at most {difference:E1} of their size"));
    }

    return passed ? 0 : 1;
}

if (args is ["time"])
{
    foreach (var name in Problem.Names)
    {
        var (present, whole, ratio) = Fit.Time(name);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {present:F1} µs, whole curve {whole:F1} µs, ratio {ratio:F2}"));
    }

    return 0;
}

if (args is ["report", var file])
{
    return new Report([.. File.ReadLines(file).Where(line => line != Row.Header).Select(Row.Parse)]).Write(Console.Out) ? 0 : 1;
}

// Without more arguments this is the main run of the README. Name one or more models, with commas between them, to run
// only a part of it. Two more numbers give the first and the last seed.
if (args is ["run", ..] and { Length: 1 or 2 or 4 })
{
    var names = args.Length == 1 ? Problem.Names : args[1].Split(',');
    var first = args.Length == 4 ? ulong.Parse(args[2], CultureInfo.InvariantCulture) : 1;
    var tasks = names.SelectMany(name => Range(first, args.Length == 4 ? ulong.Parse(args[3], CultureInfo.InvariantCulture) : Problem.MainSeeds(name))
        .SelectMany(seed => Problem.Forms.Select(form => (name, seed, form))));
    Console.WriteLine(Row.Header);

    // Each fit runs on one thread, so the results do not depend on the number of processors.
    foreach (var row in tasks.AsParallel().AsOrdered().WithMergeOptions(ParallelMergeOptions.NotBuffered)
        .WithExecutionMode(ParallelExecutionMode.ForceParallelism).Select(task => Fit.Run(task.name, task.form, task.seed)))
    {
        Console.WriteLine(row);
    }

    return 0;
}

Console.Error.WriteLine("Usage: Run.cs check | time | report <results> | run [<models> [<first seed> <last seed>]]");
return 2;

static IEnumerable<ulong> Range(ulong first, ulong last)
{
    for (var seed = first; seed <= last; seed++)
    {
        yield return seed;
    }
}
