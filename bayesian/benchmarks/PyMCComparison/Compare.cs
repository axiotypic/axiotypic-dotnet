#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.PyMCComparison
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Datasets.cs
#:include Models.cs
#:include Scoring.cs
#:include Engines.cs
#:include Study.cs
#:include Summary.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Statistics.Bayesian.PyMCComparison;

// A fresh process that fits one model. Study.Launch starts it and times it.
if (args is ["once", var once, var path, var seed, var warmup, var draws, var target])
{
    var element = JsonElement.Parse(File.ReadAllText(path)).GetProperty(once);
    var settings = new Settings(int.Parse(warmup, CultureInfo.InvariantCulture),
        int.Parse(draws, CultureInfo.InvariantCulture), double.Parse(target, CultureInfo.InvariantCulture));
    var model = Models.Build(once, element).Compile();
    var fit = model.Sample(AxiotypicEngine.Options(int.Parse(seed, CultureInfo.InvariantCulture), settings));
    Console.WriteLine(fit[model.Parameters[0].Name].Summary().Mean);
    return 0;
}

if (args is ["summarize", var results])
{
    Summary.Write(results, Console.Out);
    return 0;
}

if (args is not [("check" or "gradients" or "matched" or "defaults" or "launch") and var command, .. var models])
{
    Console.Error.WriteLine("Usage: Compare.cs check|gradients|matched|defaults|launch [model ...]");
    Console.Error.WriteLine("       Compare.cs summarize <file of recorded rows>");
    return 2;
}

var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var data = Path.GetTempFileName();
try
{
    File.WriteAllText(data, JsonSerializer.Serialize(Datasets.Create(directory)));
    var study = new Study(directory, data, Console.Out);
    var agree = true;
    foreach (var model in models is [] ? Models.Names : models)
    {
        switch (command)
        {
            case "check":
                agree &= study.Check(model);
                break;
            case "gradients":
                study.Gradients(model);
                break;
            case "matched":
                study.Fit(model, command, _ => new(1000, 1000, 0.9), repeats: 5);
                break;
            case "defaults":
                // The defaults of NutsOptions and of pm.sample.
                study.Fit(model, command, e => e == "axiotypic" ? new(500, 1000, 0.9) : new(1000, 1000, 0.8), repeats: 5);
                break;
            default:
                study.Launch(model, new(1000, 1000, 0.9), repeats: 3);
                break;
        }
    }

    return agree ? 0 : 1;
}
finally
{
    File.Delete(data);
}
