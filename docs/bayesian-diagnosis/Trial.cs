#!/usr/bin/env -S dotnet --
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Signals.cs
#:include Faults.cs
#:include UnseenFaults.cs
#:include Hierarchies.cs
#:include Selection.cs
#:include Tables.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using DiagnosisTrial;

// The assembly name gives this trial the library's internals, which hold the model graph.
if (args is ["tables", var folder])
{
    Tables.Write(folder, Console.Out);
    return;
}

if (args is not [var name, var from, var datasets])
{
    throw new ArgumentException("Give an experiment (known, unseen, forms, library or selection), the first dataset and how many. Or give tables and a folder.");
}

int first = int.Parse(from, CultureInfo.InvariantCulture), count = int.Parse(datasets, CultureInfo.InvariantCulture);
var (header, lines) = name switch
{
    "known" => (Trial.FaultsHeader, Trial.Faults(Case.All, first, count)),
    "unseen" => (Trial.FaultsHeader, Trial.Faults(Unseen.All, first, count)),
    "forms" => (Hierarchies.FormsHeader, Hierarchies.Forms(first, count)),
    "library" => (Hierarchies.LibraryHeader, Hierarchies.Library(first, count)),
    "selection" => (Selection.Header, Selection.Search(first, count)),
    _ => throw new ArgumentException($"There is no experiment '{name}'."),
};
Console.WriteLine(header);
Array.ForEach(lines, Console.WriteLine);

namespace DiagnosisTrial
{
    internal static class Trial
    {
        internal const string FaultsHeader = "case,variant,seed," + Signals.Header;

        internal static string[] Faults(Case[] cases, int first, int count) => Run(
            from c in cases
            from v in c.Variants
            from seed in Enumerable.Range(first, count)
            select (c.Name, Variant: v, seed), j =>
            {
                var options = j.Variant.Options(new NutsOptions((ulong)(1000 + j.seed)) { MaxDegreeOfParallelism = 1 });
                return $"{j.Name},{j.Variant.Name},{j.seed},{Signals.Measure(j.Variant.Build(j.seed), options, j.Variant.Response)}";
            });

        // Each fit uses one thread, so the fits run side by side. The order of the lines does not depend on timing.
        internal static string[] Run<T>(IEnumerable<T> jobs, Func<T, string> work)
        {
            var all = jobs.ToArray();
            var lines = new string[all.Length];
            Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, all.Length), EnumerablePartitionerOptions.NoBuffering),
                i => lines[i] = work(all[i]));
            return lines;
        }
    }
}
