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
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Bayesian;
using Axiotypic.Bayesian.Comparison;
using Axiotypic.Bayesian.Sampling;

if (args is not ([] or ["--fisher"]))
{
    Console.Error.WriteLine("Expected no arguments or --fisher.");
    return 2;
}

var paired = args.Length != 0;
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
    var firstSeed = paired ? 26900UL : 24000UL;
    WarmProcess(useFisher: false);
    if (paired)
    {
        WarmProcess(useFisher: true);
    }

    int[] budgets = paired ? [250, 500, 1000, 2000] : [1000];
    foreach (var draws in budgets)
    {
        for (ulong i = 1; i <= (paired ? 4UL : 3UL); i++)
        {
            var options = Fit.Options(firstSeed + i) with { Draws = draws };
            var fisherFirst = paired && i % 2 == 0;
            Measure(options, fisherFirst);
            if (paired)
            {
                Measure(options, !fisherFirst);
            }
        }
    }

    void WarmProcess(bool useFisher)
    {
        var primer = NutsSampler.SampleRecordedCore(target.Model, Fit.Options(firstSeed), null,
            useFisher, CancellationToken.None);
        if (!primer.Succeeded)
        {
            Console.Error.WriteLine($"{target.Name} primer failed: {primer.Failure.GetBaseException().Message}");
            exitCode = 1;
        }
    }

    void Measure(NutsOptions options, bool useFisher)
    {
        var fit = Fit.Measure(target, options, useFisher, CancellationToken.None);
        if (fit.Results is null)
        {
            exitCode = 1;
        }

        var estimator = useFisher ? "fisher" : "variance";
        Console.WriteLine(paired
            ? JsonSerializer.Serialize(new { Machine = machine, Estimator = estimator, Fit = fit }, json)
            : JsonSerializer.Serialize(new { Machine = machine, Fit = fit }, json));
    }
}

return exitCode;
