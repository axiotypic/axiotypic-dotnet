#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Schedule.cs
#:include Generator.cs
#:include Candidates.cs
#:include Experiments.cs
#:include Report.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

[SuppressMessage("Maintainability", "CA1515", Justification = "The paired F# script references this app to supply its own models.")]
public static class SimulationExample
{
    private static int Main(string[] args)
    {
        using var page = new ConsoleContentWriter(Console.Out);
        return Print(page, args, Candidates.Rate, Candidates.Tutoring);
    }

    public static int Print(ContentWriter page, string[] args, Func<int, int, bool, bool, Model> rate,
        Func<int[], int[], bool, Model> tutoring)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(args);
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += Cancel;
        try
        {
            if (args is [] or ["--full"])
            {
                var full = args.Length == 1;
                var results = Experiments.Run(Experiments.Plan(full), rate, tutoring, cancellation.Token);
                Report.Write(page, results, full);
                return Report.ExitCode(results);
            }

            if (args is ["--replay" or "--retry", "short" or "full", var value]
                && ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seed))
            {
                var full = args[1] == "full";
                var jobs = Experiments.Plan(full, attempts: 2);
                var job = Schedule.Select(jobs, seed, args[0] == "--retry");
                if (job is null)
                {
                    Console.Error.WriteLine("No such fit or reserved retry. Check the experiment size and fit seed.");
                    return 2;
                }

                var result = Experiments.Run([job], rate, tutoring, cancellation.Token)[0];
                Report.WriteSingle(page, result, full);
                return result.Outcome == Outcome.Completed ? 0 : 1;
            }

            Console.Error.WriteLine("Usage: [--full] or (--replay | --retry) (short | full) <fit seed>");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }

        void Cancel(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }
    }
}
