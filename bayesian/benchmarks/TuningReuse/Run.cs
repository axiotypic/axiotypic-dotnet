#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../NutsComparison/Counter.cs
#:include Problem.cs
#:include Fit.cs
#:include Study.cs
#:include Report.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.TuningReuse;

if (args is ["check"])
{
    var passed = true;
    foreach (var name in Problem.Names)
    {
        var same = Study.AgreesWithLibrary(name);
        Console.WriteLine($"{name}: {(same ? "same draws and scores as the library" : "DIFFERENT")}");
        passed &= same;
    }

    return passed ? 0 : 1;
}

// Without more arguments this is the main run of the README. Name one or more problems to run only a part of it. A pilot
// also names the methods, the first data set and the number of data sets, with commas between names.
if (args is ["run", ..] and { Length: 1 or 2 or 5 })
{
    var main = args.Length < 5;
    var problems = args.Length == 1 ? Problem.Names : args[1].Split(',');
    var methods = main ? [] : args[2].Split(',');
    var start = main ? 1 : int.Parse(args[3], CultureInfo.InvariantCulture);
    var datasets = main ? 100 : int.Parse(args[4], CultureInfo.InvariantCulture);
    Console.WriteLine(Row.Header);
    foreach (var name in problems)
    {
        // Each data set runs on one thread, so the results do not depend on the number of processors.
        foreach (var rows in Enumerable.Range(start, datasets).AsParallel().AsOrdered()
            .WithMergeOptions(ParallelMergeOptions.NotBuffered)
            .Select(dataset => Study.Run(name, dataset, main ? Study.MainMethods(dataset) : methods)))
        {
            rows.ForEach(Console.WriteLine);
        }
    }

    return 0;
}

if (args is ["report", var file])
{
    new Report([.. File.ReadLines(file).Where(line => line != Row.Header).Select(Row.Parse)]).Write(Console.Out);
    return 0;
}

Console.Error.WriteLine("Usage: Run.cs check | report <results> | run [<problems> [<methods> <first data set> <number of data sets>]]");
return 2;
