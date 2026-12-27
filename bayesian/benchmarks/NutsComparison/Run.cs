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
using static Axiotypic.Bayesian.Sampling.MassSchedule;

if (args is not ([] or ["--fisher"] or ["--schedules"]))
{
    Console.Error.WriteLine("Expected no arguments, --fisher or --schedules.");
    return 2;
}

var paired = args is ["--fisher"];
var schedules = args is ["--schedules"];
// Counterbalance order across seeds. The two discounted arms share the same observation weights.
MassSchedule[][] orders =
[
    [Windowed, Discounted, Smooth], [Smooth, Windowed, Discounted], [Discounted, Smooth, Windowed],
    [Smooth, Discounted, Windowed], [Discounted, Windowed, Smooth], [Windowed, Smooth, Discounted],
];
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
    var firstSeed = schedules ? 27100UL : paired ? 26900UL : 24000UL;
    if (schedules)
    {
        foreach (var schedule in orders[0])
        {
            WarmProcess(schedule);
        }

        for (var i = 0; i < orders.Length; i++)
        {
            foreach (var schedule in orders[i])
            {
                Measure(Fit.Options(firstSeed + (ulong)i + 1), schedule);
            }
        }

        continue;
    }

    WarmProcess(Variance);
    if (paired)
    {
        WarmProcess(Windowed);
    }

    int[] budgets = paired ? [250, 500, 1000, 2000] : [1000];
    foreach (var draws in budgets)
    {
        for (ulong i = 1; i <= (paired ? 4UL : 3UL); i++)
        {
            var options = Fit.Options(firstSeed + i) with { Draws = draws };
            var fisherFirst = paired && i % 2 == 0;
            Measure(options, fisherFirst ? Windowed : Variance);
            if (paired)
            {
                Measure(options, fisherFirst ? Variance : Windowed);
            }
        }
    }

    void WarmProcess(MassSchedule schedule)
    {
        var primer = NutsSampler.SampleRecordedCore(target.Model, Fit.Options(firstSeed), null,
            schedule, CancellationToken.None);
        if (!primer.Succeeded)
        {
            Console.Error.WriteLine($"{target.Name} primer failed: {primer.Failure.GetBaseException().Message}");
            exitCode = 1;
        }
    }

    void Measure(NutsOptions options, MassSchedule schedule)
    {
        var fit = Fit.Measure(target, options, schedule, CancellationToken.None);
        if (fit.Results is null)
        {
            exitCode = 1;
        }

        if (schedules)
        {
            var metrics = fit.Results?.Work.Metrics;
            var row = new { Machine = machine, Schedule = schedule.ToString(), Fit = fit, Metrics = metrics };
            Console.WriteLine(JsonSerializer.Serialize(row, json));
            return;
        }

        var estimator = schedule == Windowed ? "fisher" : "variance";
        Console.WriteLine(paired
            ? JsonSerializer.Serialize(new { Machine = machine, Estimator = estimator, Fit = fit }, json)
            : JsonSerializer.Serialize(new { Machine = machine, Fit = fit }, json));
    }
}

return exitCode;
