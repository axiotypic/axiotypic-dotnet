#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Bayesian.NutsComparison
#:project ../../src/Axiotypic.Bayesian/Axiotypic.Bayesian.csproj
#:include ../../test/Axiotypic.Bayesian.Tests/PublishedRadon.cs
#:include Targets.cs
#:include Scoring.cs
#:include Counter.cs
#:include Work.cs
#:include Comparison.cs
#:include DiscountedAdam.cs
#:include StepTrial.cs
#:include StepStudy.cs
#:include ScheduleTrial.cs
#:include ProgressTrial.cs
#:include CompletionTrial.cs
#:include RankTrial.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Bayesian;
using Axiotypic.Bayesian.Comparison;
using Axiotypic.Bayesian.Sampling;

if (args is not ([] or ["--fisher"] or ["--schedule"] or ["--schedules"] or ["--progress"] or ["--completion"] or ["--rank"]
    or ["--adam"] or ["--adam", "--paths"] or ["--steps"] or ["--steps", _]))
{
    Console.Error.WriteLine("Usage: Run.cs [--fisher | --schedule | --schedules | --progress | --completion | --rank | --adam [--paths] | --steps [new trace path]]");
    return 2;
}

var paired = args is ["--fisher"];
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
if (args is ["--completion"])
{
    foreach (var model in new[] { Target.Gaussian(false), Target.Radon(fixture) })
    {
        foreach (var workers in new[] { 1, 2 })
        {
            for (var round = -2; round < 8; round++)
            {
                var options = Fit.Options((ulong)(84601 + round)) with { Chains = 2, MaxDegreeOfParallelism = workers };
                // Join each trial on the console thread, outside the timed sections.
                var trial = CompletionTrial.MeasureAsync(model, options, (round + 4) % 4).GetAwaiter().GetResult();
                if (round >= 0)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { Machine = machine, Trial = trial }, json));
                }
            }
        }
    }

    return 0;
}

if (args is ["--progress"])
{
    var progressJson = new JsonSerializerOptions(json);
    progressJson.Converters.Add(new JsonStringEnumConverter());
    foreach (var model in new[] { Target.Gaussian(false), Target.Radon(fixture) })
    {
        foreach (var chains in new[] { 2, 4, 8 })
        {
            var settings = Fit.Options(28000) with { Chains = chains, MaxDegreeOfParallelism = chains };
            _ = ProgressTrial.Measure(model, settings, monitorFirst: false);
            for (ulong seed = 28001; seed <= 28006; seed++)
            {
                var trial = ProgressTrial.Measure(model, settings with { Seed = seed }, monitorFirst: seed % 2 == 0);
                Console.WriteLine(JsonSerializer.Serialize(new { Machine = machine, Trial = trial }, progressJson));
            }
        }
    }

    return 0;
}

Target[] targets = [Target.Funnel(true), Target.Funnel(false), Target.Gaussian(false), Target.Gaussian(true),
    Target.Radon(fixture)];
var exitCode = 0;
using var traces = args is ["--steps", var path]
    ? new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write)) : null;
foreach (var target in targets)
{
    if (args is ["--schedules"])
    {
        // Keep the stronger discount and earlier refresh trial separate from --schedule.
        var windowed = ("Windowed", MassAdaptationMode.WindowedFisher);
        var discounted = ("Discounted", MassAdaptationMode.StrongDiscountFisher);
        var smooth = ("Smooth", MassAdaptationMode.EarlySmoothFisher);
        (string Name, MassAdaptationMode Mode)[][] orders =
        [
            [windowed, discounted, smooth], [smooth, windowed, discounted], [discounted, smooth, windowed],
            [smooth, discounted, windowed], [discounted, windowed, smooth], [windowed, smooth, discounted],
        ];
        var settings = Fit.Options(27100);
        foreach (var (name, mode) in orders[0])
        {
            var warm = NutsSampler.SampleRecordedCore(target.Model, settings, null, mode, CancellationToken.None);
            if (!warm.Succeeded)
            {
                Console.Error.WriteLine($"{target.Name} {name} primer failed: {warm.Failure.GetBaseException().Message}");
                exitCode = 1;
            }
        }

        for (var i = 0; i < orders.Length; i++)
        {
            var options = settings with { Seed = 27101UL + (ulong)i };
            foreach (var (name, mode) in orders[i])
            {
                var fit = Fit.Measure(target, options, mode, CancellationToken.None);
                if (fit.Results is null)
                {
                    exitCode = 1;
                }

                var row = new { Machine = machine, Schedule = name, Fit = fit, Metrics = fit.Results?.Work.Metrics };
                Console.WriteLine(JsonSerializer.Serialize(row, json));
            }
        }

        continue;
    }

    if (args is ["--rank"])
    {
        var rankJson = new JsonSerializerOptions(json);
        rankJson.Converters.Add(new JsonStringEnumConverter());
        MassAdaptationMode[] modes = [MassAdaptationMode.WindowedFisher, MassAdaptationMode.LowRankFisher];
        for (var scenario = 0; scenario < (target.Name == "rotated" ? 2 : 1); scenario++)
        {
            var starts = scenario == 0 ? null : RankTrial.DifficultStarts();
            foreach (var mode in modes)
            {
                var primer = RankTrial.Measure(target, Fit.Options(29000), mode, starts, CancellationToken.None);
                if (primer.Fit.Results is null)
                {
                    Console.Error.WriteLine($"{target.Name} {mode} primer failed.");
                    exitCode = 1;
                }
            }

            for (ulong seed = 29001; seed <= 29004; seed++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var mode = modes[((int)seed + j) % 2];
                    var trial = RankTrial.Measure(target, Fit.Options(seed), mode, starts, CancellationToken.None);
                    if (trial.Fit.Results is null)
                    {
                        exitCode = 1;
                    }

                    Console.WriteLine(JsonSerializer.Serialize(new { Machine = machine, Trial = trial }, rankJson));
                }
            }
        }

        continue;
    }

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

    if (args is ["--steps", ..])
    {
        foreach (var adam in new[] { false, true })
        {
            var optimizer = new StepTrial(adam, includePaths: false, StepProtocol.Final).Optimizer;
            var warm = NutsSampler.SampleRecordedCore(target.Model, Fit.Options(27000), null, MassAdaptationMode.Position,
                CancellationToken.None, optimizer);
            if (!warm.Succeeded)
            {
                Console.Error.WriteLine($"{target.Name} primer (Adam={adam}) failed: {warm.Failure.GetBaseException().Message}");
                exitCode = 1;
            }
        }

        foreach (var warmup in new[] { 100, 500 })
        {
            for (ulong seed = 27001; seed <= 27004; seed++)
            {
                var first = seed % 2 == 0;
                foreach (var adam in new[] { first, !first })
                {
                    var trial = new StepTrial(adam, traces is not null, StepProtocol.Final);
                    var settings = Fit.Options(seed) with { Warmup = warmup };
                    var fit = Fit.Measure(target, settings, MassAdaptationMode.Position, CancellationToken.None, trial);
                    if (fit.Results is null)
                    {
                        exitCode = 1;
                    }

                    var optimizer = adam ? "Adam" : "Dual";
                    var tuning = trial.Chains.Select(c => new
                    {
                        c.WarmupAcceptance,
                        c.RetainedAcceptance,
                        Segments = c.Segments.Select(s => new { s.Updates, Final = s.FinalEstimate, s.SettledAt }),
                    });
                    var row = new { Machine = machine, Optimizer = optimizer, Fit = fit, Tuning = tuning };
                    Console.WriteLine(JsonSerializer.Serialize(row, json));
                    if (traces is not null)
                    {
                        var paths = trial.Chains.Select(c => StepUpdate.Trace(c.Path!));
                        traces.WriteLine(JsonSerializer.Serialize(new { fit.Model, seed, warmup, optimizer, Paths = paths }, json));
                    }
                }
            }
        }

        continue;
    }

    if (args is ["--adam", ..])
    {
        foreach (var warmup in new[] { 200, 500 })
        {
            var settings = Fit.Options(26000) with { Warmup = warmup };
            foreach (var adam in new[] { false, true })
            {
                var optimizer = new StepTrial(adam, includePaths: false).Optimizer;
                var warm = NutsSampler.SampleRecordedCore(target.Model, settings, null, MassAdaptationMode.Position,
                    CancellationToken.None, optimizer);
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
                    var fit = Fit.Measure(target, settings with { Seed = seed }, MassAdaptationMode.Position,
                        CancellationToken.None, trial);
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
            Estimator(useFisher), CancellationToken.None);
        if (!primer.Succeeded)
        {
            Console.Error.WriteLine($"{target.Name} primer failed: {primer.Failure.GetBaseException().Message}");
            exitCode = 1;
        }
    }

    void Measure(NutsOptions options, bool useFisher)
    {
        var fit = Fit.Measure(target, options, Estimator(useFisher), CancellationToken.None);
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

static MassAdaptationMode Estimator(bool fisher) =>
    fisher ? MassAdaptationMode.WindowedFisher : MassAdaptationMode.Position;
