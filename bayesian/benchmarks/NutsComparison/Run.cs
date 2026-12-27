#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Bayesian.NutsComparison
#:project ../../src/Axiotypic.Bayesian/Axiotypic.Bayesian.csproj
#:include ../../test/Axiotypic.Bayesian.Tests/PublishedRadon.cs
#:include Targets.cs
#:include Scoring.cs
#:include Work.cs
#:include Comparison.cs
#:include StepStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Bayesian.Comparison;
using Axiotypic.Bayesian.Sampling;

if (args is not ([] or ["--steps"] or ["--steps", _]))
{
    Console.Error.WriteLine("Expected no arguments or --steps [new trace path].");
    return 2;
}

var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var fixture = Path.Combine(directory, "../../test/Axiotypic.Bayesian.Tests/ReferenceValues/published_posteriors.json");
var info = new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true, UseShellExecute = false };
using var sdk = Process.Start(info)!;
var version = sdk.StandardOutput.ReadToEnd().Trim();
sdk.WaitForExit();
if (sdk.ExitCode != 0)
{
    return sdk.ExitCode;
}

var machine = new
{
    Sdk = version,
    Runtime = RuntimeInformation.FrameworkDescription,
    OS = RuntimeInformation.OSDescription,
    Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
    LogicalProcessors = Environment.ProcessorCount,
};
var json = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
Target[] targets = [Target.Funnel(true), Target.Funnel(false), Target.Gaussian(false), Target.Gaussian(true),
    Target.Radon(fixture)];
var exitCode = 0;
var paired = args.Length != 0;
using var traces = args.Length == 2 ? new StreamWriter(File.Open(args[1], FileMode.CreateNew, FileAccess.Write)) : null;
foreach (var target in targets)
{
    var primerSeed = paired ? 27000UL : 24000UL;
    Prime(StepOptimizer.Dual);
    if (paired)
    {
        Prime(StepOptimizer.Adam);
    }

    int[] budgets = paired ? [100, 500] : [500];
    foreach (var warmup in budgets)
    {
        for (var seed = primerSeed + 1; seed <= primerSeed + (paired ? 4UL : 3UL); seed++)
        {
            var adamFirst = paired && seed % 2 == 0;
            Measure(seed, warmup, adamFirst ? StepOptimizer.Adam : StepOptimizer.Dual);
            if (paired)
            {
                Measure(seed, warmup, adamFirst ? StepOptimizer.Dual : StepOptimizer.Adam);
            }
        }
    }

    void Prime(StepOptimizer method)
    {
        var primer = NutsSampler.SampleRecordedCore(target.Model, Fit.Options(primerSeed), null, method, CancellationToken.None);
        if (!primer.Succeeded)
        {
            Console.Error.WriteLine($"{target.Name} primer failed: {primer.Failure.GetBaseException().Message}");
            exitCode = 1;
        }
    }

    void Measure(ulong seed, int warmup, StepOptimizer method)
    {
        var options = Fit.Options(seed) with { Warmup = warmup };
        var study = paired ? new StepStudy(method) : null;
        var fit = Fit.Measure(target, options, study, CancellationToken.None);
        if (fit.Results is null)
        {
            exitCode = 1;
        }

        if (study is null)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { Machine = machine, Fit = fit }, json));
            return;
        }

        var optimizer = method.ToString();
        var row = new { Machine = machine, Optimizer = optimizer, Fit = fit, Tuning = study.Chains };
        Console.WriteLine(JsonSerializer.Serialize(row, json));
        traces?.WriteLine(JsonSerializer.Serialize(new { fit.Model, seed, warmup, optimizer, study.Paths }, json));
    }
}

return exitCode;
