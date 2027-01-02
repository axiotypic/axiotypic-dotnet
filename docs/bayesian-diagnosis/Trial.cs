#!/usr/bin/env -S dotnet --
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Signals.cs
#:include Faults.cs
#:include UnseenFaults.cs
#:include Published.cs
#:include Putts.cs
#:include Checks.cs
#:include Twin.cs
#:include KnownFaults.cs
#:include Hierarchies.cs
#:include Slopes.cs
#:include Selection.cs
#:include Loop.cs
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

if (args is ["calibration"])
{
    Array.ForEach([KnownFaults.CalibrationHeader, .. KnownFaults.Calibrate()], Console.WriteLine);
    return;
}

// A fourth argument names a copy of the published golf data.
if (args is [_, _, _, var path])
{
    Putts.Published = Putts.Read(path);
}

if (args is not [var name, var from, var datasets, ..])
{
    throw new ArgumentException("Give an experiment (known, unseen, published, pilot, depth, chains, golf, starts, forms, refits, repairs, faults, library, rule, slopes, slope-repairs, selection, loop, loop-forms, loop-crossed or loop-peaks), the first dataset and how many. "
        + "Or give calibration alone, or tables and a folder.");
}

int first = int.Parse(from, CultureInfo.InvariantCulture), count = int.Parse(datasets, CultureInfo.InvariantCulture);
var (header, lines) = name switch
{
    "known" => (Trial.FaultsHeader, Trial.Faults(Case.All, first, count)),
    "unseen" => (Trial.FaultsHeader, Trial.Faults(Unseen.All, first, count)),
    "published" => (Trial.FaultsHeader, Trial.Faults([.. Published.All, .. Published.Golf], first, count)),
    "pilot" => (Trial.FaultsHeader, Trial.Pilots(first, count)),
    "depth" => (Trial.FaultsHeader, Trial.Depths(first, count)),
    "chains" => (Checks.ChainsHeader, Checks.Chains(first, count)),
    "golf" => (Checks.GolfHeader, Checks.Golf(first, count)),
    "starts" => (Checks.StartsHeader, Checks.Planets(first, count)),
    "forms" => (Hierarchies.FormsHeader, Hierarchies.Forms(first, count)),
    "refits" => (Hierarchies.RefitsHeader, Hierarchies.Refits(first, count)),
    "repairs" => (Hierarchies.RepairsHeader, Hierarchies.Repairs(first, count)),
    "faults" => (KnownFaults.Header, KnownFaults.Runs(first, count)),
    "library" => (Hierarchies.LibraryHeader, Hierarchies.Library(first, count)),
    "rule" => (Hierarchies.RuleHeader, Hierarchies.Rule(first, count)),
    "slopes" => (Slopes.Header, Slopes.Rule(first, count)),
    "slope-repairs" => (Slopes.RepairsHeader, Slopes.Repairs(first, count)),
    "selection" => (Selection.Header, Selection.Search(first, count)),
    "loop" => (Loop.Header, Loop.Faults(first, count)),
    "loop-forms" => (Loop.Header, Loop.Forms(first, count)),
    "loop-crossed" => (Loop.Header, Loop.Mixed(["crossed", "crossed-effects"], first, count)),
    "loop-peaks" => (Loop.Header, Loop.Mixed(["groups-and-mixture", "groups-and-sign", "groups-and-near-peaks"], first, count)),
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
                return $"{j.Name},{j.Variant.Name},{j.seed},{Signals.Measure(j.Variant.Build(j.seed), options, j.Variant.Response, j.Variant.Starts)}";
            });

        // The article advises to fit fast and fail fast. These fits have 200 warm-up steps and 200 draws in place of 500 and 1,000.
        internal static string[] Pilots(int first, int count) => Faults([.. from c in (Case[])[.. Case.All, .. Unseen.All, .. Published.All, .. Published.Golf]
            where c.Name != "too-short"
            select c with
            {
                Variants = [.. c.Variants.Where(v => v.Name is "original" or "fix")
                    .Select(v => v with { Options = o => v.Options(o) with { Warmup = 200, Draws = 200 } })],
            }], first, count);

        // Six faults whose fits stopped at the depth limit, at the default limit of 10, at 12 and with the intended fix.
        // A limit of 12 allows four times as many steps.
        internal static string[] Depths(int first, int count) => Faults([.. from c in (Case[])[.. Case.All, .. Unseen.All]
            where c.Name is "noncentered-strong" or "off-center" or "unidentified" or "separation" or "many-rows" or "twin-predictors"
            let original = c.Variants.Single(v => v.Name == "original")
            let deeper = original with { Name = "depth-12", Options = o => original.Options(o) with { MaxDepth = 12 } }
            select c with { Variants = [original, deeper, c.Variants.Single(v => v.Name == "fix")] }],
            first, count);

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
