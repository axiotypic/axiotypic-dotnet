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
#:include FisherTrial.cs
#:include ScheduleTrial.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Bayesian.Comparison;
using Axiotypic.Bayesian.Sampling;

if (args is not ([] or ["--fisher"] or ["--schedule"]))
{
    Console.Error.WriteLine("Usage: Run.cs [--fisher | --schedule]");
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
    if (args is ["--schedule"])
    {
        MassAdaptationMode[] modes = [MassAdaptationMode.WindowedFisher, MassAdaptationMode.DiscountedFisher,
            MassAdaptationMode.SmoothFisher];
        foreach (var iterations in new[] { 200, 500 })
        {
            var settings = Fit.Options(27000) with { Warmup = iterations };
            foreach (var mode in modes)
            {
                var warm = NutsSampler.SampleRecordedCore(target.Model, settings, null, mode, CancellationToken.None);
                if (!warm.Succeeded)
                {
                    Console.Error.WriteLine($"{target.Name} {mode} primer failed: {warm.Failure.GetBaseException().Message}");
                    exitCode = 1;
                }
            }

            // Each schedule runs first, second and third exactly once per target and budget.
            for (var i = 0; i < modes.Length; i++)
            {
                var options = settings with { Seed = 27001UL + (ulong)i };
                for (var j = 0; j < modes.Length; j++)
                {
                    var mode = modes[(i + j) % modes.Length];
                    var trial = ScheduleTrial.Measure(target, options, mode, CancellationToken.None);
                    if (trial.Fit.Results is null)
                    {
                        exitCode = 1;
                    }

                    Console.WriteLine(JsonSerializer.Serialize(new { Machine = machine, Trial = trial }, json));
                }
            }
        }

        continue;
    }

    if (args is ["--fisher"])
    {
        foreach (var fisher in new[] { false, true })
        {
            var mode = fisher ? MassAdaptationMode.WindowedFisher : MassAdaptationMode.Position;
            var warm = NutsSampler.SampleRecordedCore(target.Model, Fit.Options(25000), null, mode,
                CancellationToken.None);
            if (!warm.Succeeded)
            {
                Console.Error.WriteLine($"{target.Name} primer (Fisher={fisher}) failed: {warm.Failure.GetBaseException().Message}");
                exitCode = 1;
            }
        }

        for (ulong seed = 25001; seed <= 25003; seed++)
        {
            // Alternate which estimator runs first within each pair.
            var first = seed % 2 == 0;
            foreach (var fisher in new[] { first, !first })
            {
                var trial = FisherTrial.Measure(target, seed, fisher, CancellationToken.None);
                if (trial.Checkpoints.Any(fit => fit.Results is null)
                    || trial.AtBudget?.Results is null || trial.BudgetFailure is not null)
                {
                    exitCode = 1;
                }

                Console.WriteLine(JsonSerializer.Serialize(new { Machine = machine, Trial = trial }, json));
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
