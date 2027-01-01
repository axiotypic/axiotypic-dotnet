#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include PowerPlan.cs
#:include Experiment.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Axiotypic.Content;
using static Axiotypic.Statistics.Bayesian.Samples.Planning.PowerPlan;

namespace Axiotypic.Statistics.Bayesian.Samples.Planning;

[SuppressMessage("Maintainability", "CA1515", Justification = "The F# script supplies its own analysis to this app.")]
public static class PowerExample
{
    private static int Main(string[] args) => Run(args, Experiment.Analysis);

    public static int Run(string[] args, Func<double, double, double, Model> analysis)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(analysis);
        if (args is not ([] or ["run" or "short" or "interrupt" or "read", _]))
        {
            Console.Error.WriteLine("Usage: [(run | short | interrupt | read) <private file.studies>]");
            return 2;
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += Cancel;
        try
        {
            var mode = args.Length == 0 ? "short" : args[0];
            using Stream saved = args.Length == 0 ? new MemoryStream() : OpenFile(mode, args[1]);
            if (mode != "read")
            {
                var plan = PowerPlan.Create(mode);
                foreach (var (name, value) in plan.Settings())
                {
                    Console.Error.WriteLine($"{name} = {value}");
                }

                Experiment.Run(saved, plan, analysis, stop.Token);
                saved.Position = 0;
            }

            var studies = StudySimulation.Load(saved);
            return Report(Experiment.Check(studies), studies);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(error is InvalidDataException ? error.Message : "Cannot read or create the study file.");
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

    private static FileStream OpenFile(string mode, string path)
    {
        if (mode == "read")
        {
            return File.OpenRead(path);
        }

        if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
        }

        return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
    }

    private static int Report(PowerPlan plan, SavedStudies studies)
    {
        using var page = new ConsoleContentWriter(Console.Out);
        var primary = studies.Reports[0];
        var sampler = Sampler(primary.Outcomes[0].Study.AnalysisSeed);
        var rate = primary.GetRate(result => result["probability"] > Threshold, Level);
        var disagreements = primary.Outcomes.Count(row => row.TryGetResult(out var result)
            && (result["probability"] > Threshold) != ExactClaim(row.Study.Index));

        page.WriteLine($"Seed {primary.Seed}, {primary.Size} per group. Worker limit {plan.Workers}.");
        page.WriteLine($"{sampler.Chains} chains, {sampler.Warmup} warmup steps and {sampler.Draws} draws per chain.");
        page.WriteLine($"{primary.Scheduled} scheduled, {primary.Completed} completed, {rate.Met} claims.");
        foreach (var row in primary.Outcomes.Where(row => row.Status != StudyStatus.Completed))
        {
            WriteAttempt(row, row.Study.Index, 0);
        }

        if (studies.Reports.Count == 2)
        {
            WriteAttempt(studies.Reports[1].Outcomes[0], RetryStudy, 1);
        }

        if (rate.Missing > 0)
        {
            page.WriteLine($"Power unresolved. Possible share of claims {100 * rate.LowestRate:F2}% to {100 * rate.HighestRate:F2}%.");
        }
        else
        {
            page.WriteLine($"Share of claims {100 * rate.Rate:F3}%. Exact and fitted decisions differ in {disagreements} studies.");
        }

        page.WriteLine($"95% Wilson interval {100 * rate.Lower:F2}% to {100 * rate.Upper:F2}%.");
        if (plan.Scenario != "run")
        {
            page.WriteLine("Illustration only. Use run for the power check.");
            return 0;
        }

        page.WriteLine($"Exact power {100 * ExactPower:F4}%. Allow {100 * plan.Allowance:F2} percentage points.");
        var passed = rate.Missing == 0 && Math.Abs(rate.Rate - ExactPower) <= plan.Allowance
            && disagreements <= plan.Studies * MaxDisagreement;
        page.WriteLine(passed ? "Power check passed." : "Power check did not pass.");
        return passed ? 0 : 1;

        void WriteAttempt(StudyOutcome<SavedStudyResult> row, int study, int attempt)
        {
            var reason = row.Failure is SavedStudyException failure ? $" ({JsonEncodedText.Encode(failure.TypeName)})" : "";
            page.WriteLine($"Study {study}, attempt {attempt}, seed {row.Study.AnalysisSeed}: {row.Status}{reason}");
        }
    }
}
