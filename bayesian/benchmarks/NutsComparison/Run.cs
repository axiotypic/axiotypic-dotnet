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
#:include DiscountedAdam.cs
#:include StepTrial.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Bayesian.Comparison;
using Axiotypic.Bayesian.Sampling;

if (args is not ([] or ["--adam"] or ["--adam", "--paths"]))
{
    Console.Error.WriteLine("Usage: Run.cs [--adam [--paths]]");
    return 1;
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
foreach (var target in targets)
{
    if (args.Length > 0)
    {
        foreach (var warmup in new[] { 200, 500 })
        {
            var settings = Fit.Options(26000) with { Warmup = warmup };
            foreach (var adam in new[] { false, true })
            {
                var optimizer = new StepTrial(adam, includePaths: false).Optimizer;
                var warm = NutsSampler.SampleRecordedCore(target.Model, settings, null, optimizer, CancellationToken.None);
                if (!warm.Succeeded)
                {
                    Console.Error.WriteLine($"{target.Name} primer (Adam={adam}) failed: {warm.Failure.GetBaseException().Message}");
                    exitCode = 1;
                }
            }

            for (ulong seed = 26001; seed <= 26003; seed++)
            {
                var first = seed % 2 == 0;
                foreach (var adam in new[] { first, !first })
                {
                    var trial = new StepTrial(adam, includePaths: args.Length == 2);
                    var fit = Fit.Measure(target, settings with { Seed = seed }, CancellationToken.None, trial);
                    if (fit.Results is null)
                    {
                        exitCode = 1;
                    }

                    var optimizer = adam ? "DiscountedAdam" : "DualAveraging";
                    double? acceptance = fit.Results is null ? null : trial.Chains.Average(c => c.RetainedAcceptance);
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        Machine = machine,
                        Optimizer = optimizer,
                        Fit = fit,
                        Tuning = trial.Chains,
                        RetainedAcceptance = acceptance,
                        Passed = fit.Passed && acceptance is double a && Math.Abs(a - settings.TargetAcceptance) <= 0.05,
                    }, json));
                }
            }
        }

        continue;
    }

    var primer = NutsSampler.SampleRecorded(target.Model, Fit.Options(24000));
    if (!primer.Succeeded)
    {
        Console.Error.WriteLine($"{target.Name} primer failed: {primer.Failure.GetBaseException().Message}");
        exitCode = 1;
    }

    for (ulong seed = 24001; seed <= 24003; seed++)
    {
        var fit = Fit.Measure(target, Fit.Options(seed), CancellationToken.None);
        if (fit.Results is null)
        {
            exitCode = 1;
        }

        Console.WriteLine(JsonSerializer.Serialize(new { Machine = machine, Fit = fit }, json));
    }
}

return exitCode;
