#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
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
var current = Path.Combine(AppContext.BaseDirectory, "Compare.dll");
switch (args)
{
    case ["path"]:
        Console.WriteLine(current);
        break;
    case ["grid", var file]:
        Grid.Run(file);
        break;
    case ["trial", var model, var workers, var seed]:
        Trial.Run(model, int.Parse(workers, CultureInfo.InvariantCulture),
            ulong.Parse(seed, CultureInfo.InvariantCulture));
        break;
    case ["trial", var name, var count, var stream, var cap]:
        Trial.Run(name, int.Parse(count, CultureInfo.InvariantCulture),
            ulong.Parse(stream, CultureInfo.InvariantCulture), int.Parse(cap, CultureInfo.InvariantCulture));
        break;
    case ["limits", var table]:
        Limits.Run(current, table);
        break;
    case ["summarize", var input, var summary]:
        LimitSummary.Write(input, summary);
        break;
    case ["run" or "smoke", var alternate, var output]:
        Comparison.Run(current, alternate, output, args[0]);
        break;
    case ["sizes" or "allowance", var baseline, var results]:
        Comparison.Run(baseline, current, results, args[0]);
        break;
    default:
        Console.Error.WriteLine("Use path, grid <new.csv>, sizes <baseline.dll> <new.csv>, " +
            "allowance <baseline.dll> <new.csv>, limits <new.csv>, summarize <limits.csv> <new.csv>, " +
            "smoke <alternate.dll> <new.csv> " +
            "or run <alternate.dll> <new.csv>.");
        return 1;
}

return 0;
