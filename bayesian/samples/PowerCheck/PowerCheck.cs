#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include PowerPlan.cs
#:include Experiment.cs
#:include PowerRecord.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian.Samples.Planning;

[SuppressMessage("Maintainability", "CA1515", Justification = "The F# script supplies its own analysis to this app.")]
public static class PowerExample
{
    private static int Main(string[] args) => Run(args, Experiment.Analysis);

    public static int Run(string[] args, Func<double, double, double, Model> analysis)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(analysis);
        if (args is not ["run" or "short" or "interrupt" or "read", var folder])
        {
            Console.Error.WriteLine("Usage: (run | short | interrupt | read) <private folder>");
            return 2;
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += Cancel;
        try
        {
            if (args[0] != "read")
            {
                var plan = PowerPlan.Create(args[0]);
                StudyFiles.SavePlan(folder, plan);
                var workers = args[0] == "interrupt" ? 1 : 4;
                var results = Experiment.Run(plan, workers, analysis, stop.Token);
                StudyFiles.SaveResults(folder, results);
            }

            var (saved, record) = StudyFiles.Read(folder);
            return Report(saved, record);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(error is InvalidDataException ? error.Message : "Cannot read or create the study files.");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }

        void Cancel(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            stop.Cancel();
        }
    }

    private static int Report(PowerPlan plan, PowerRecord record)
    {
        using var page = new ConsoleContentWriter(Console.Out);
        var design = plan.Design;
        var rate = record.Summary;
        var sampler = design.Sampler;
        page.WriteLine($"Seed {design.Seed}, {design.GroupSize} per group. Worker limit {record.Workers}.");
        page.WriteLine($"{plan.Jobs[0].Chains} chains, {sampler.Warmup} warmup steps and {sampler.Draws} draws per chain.");
        page.WriteLine($"{rate.Scheduled} scheduled, {rate.Completed} completed, {rate.Claims} claims.");
        foreach (var row in record.Results.Where(r => r.Status != StudyStatus.Completed || r.Job.Attempt != 0))
        {
            var reason = row.Reason is null ? "" : $" ({JsonEncodedText.Encode(row.Reason)})";
            page.WriteLine($"Study {row.Job.Study}, attempt {row.Job.Attempt}, seed {row.Job.FitSeed}: {row.Status}{reason}");
        }

        if (rate.Rate is not { } power)
        {
            page.WriteLine($"Power unresolved. Possible share of claims {100 * rate.Lowest:F2}% to {100 * rate.Highest:F2}%.");
        }
        else
        {
            page.WriteLine($"Share of claims {100 * power:F3}%. Exact and fitted decisions differ in {rate.Disagreements} studies.");
        }

        page.WriteLine($"95% Wilson interval {100 * rate.Lower:F2}% to {100 * rate.Upper:F2}%.");
        if (design.Scenario != "run")
        {
            page.WriteLine("Illustration only. Use run for the power check.");
            return 0;
        }

        page.WriteLine($"Exact power {100 * design.ExactPower:F4}%. Allow {100 * design.Allowance:F2} percentage points.");
        var passed = rate.Rate.HasValue && Math.Abs(rate.Rate.Value - design.ExactPower) <= design.Allowance
            && rate.Disagreements <= design.Studies * design.MaxDisagreement;
        page.WriteLine(passed ? "Power check passed." : "Power check did not pass.");
        return passed ? 0 : 1;
    }
}
