#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../../bayesian/src/Axiotypic.Bayesian/Axiotypic.Bayesian.csproj
#:include ../nuts-target-acceptance/Models.cs
#:include Comparison.cs
#:include Grid.cs
#:include Limits.cs
#:include LimitSummary.cs
#:include Trial.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using NutsMemory;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 5)
{
    throw new ArgumentException("Supply four Compare.dll paths in build order and a new output CSV.");
}

string[] builds = ["main", "before", "oneMiB", "beforeOneMiB"];
string[] models = [.. Limits.Models, "normal-32768"];
int[] order = [0, 1, 3, 2];
for (var i = 0; i < builds.Length; i++)
{
    var current = File.ReadAllBytes(Library(args[i]));
    for (var j = 0; j < i; j++)
    {
        if (current.AsSpan().SequenceEqual(File.ReadAllBytes(Library(args[j]))))
        {
            throw new InvalidOperationException("Two builds use the same sampler.");
        }
    }
}

using var log = new StreamWriter(File.Open(args[4], FileMode.CreateNew, FileAccess.Write)) { AutoFlush = true };
log.WriteLine("model,seed,order,build,workers,peakBytes," + Comparison.Measurements);
for (var seed = 1; seed <= 4; seed++)
{
    foreach (var name in models)
    {
        string? expected = null;
        for (var position = 0; position < order.Length; position++)
        {
            // Each build runs in each position once and follows each other build once.
            var index = (order[position] + seed - 1) % builds.Length;
            var fields = Comparison.Measure(args[index], name, 4, seed);
            var digest = fields[(fields.AsSpan().LastIndexOf(',') + 1)..];
            expected ??= digest;
            if (digest != expected)
            {
                throw new InvalidOperationException($"Draws or diagnostics differ for {name}, seed {seed}.");
            }

            log.WriteLine($"{name},{seed},{position},{builds[index]},4,{fields}");
            Console.WriteLine($"{DateTime.UtcNow:HH:mm:ss} {name} seed {seed}, {builds[index]}");
        }
    }
}

static string Library(string path) => Path.Combine(Path.GetDirectoryName(path)!, "Axiotypic.Bayesian.dll");
