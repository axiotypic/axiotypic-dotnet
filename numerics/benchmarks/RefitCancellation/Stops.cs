#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
#:include Cases.cs
#:include Trial.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var output = Path.GetFullPath(args[0]);
var rounds = args.Contains("smoke") ? 1 : 9;
using var times = File.CreateText(Path.Combine(output, "stops.csv"));
times.WriteLine("case,workers,location,round,active,exitUs,catchUs,lateBodies,lateFits,lateOperations,lateEnds,"
    + "lateRecords,records,bytes,totalMs,gapUs,operation,operationUs");
foreach (var batch in Batch.All())
{
    Console.WriteLine(batch.Name);
    var expected = File.ReadAllBytes(Path.Combine(output, $"{batch.Name}.json"));
    for (var i = -2; i < rounds; i++)
    {
        foreach (var workers in i % 2 == 0 ? new[] { 1, 2 } : new[] { 2, 1 })
        {
            foreach (var location in batch.Stops.Prepend("trace"))
            {
                var line = new Trial().Measure(batch, workers, location, i, expected);
                if (i >= 0)
                {
                    times.WriteLine(line);
                }
            }
        }
    }
}
