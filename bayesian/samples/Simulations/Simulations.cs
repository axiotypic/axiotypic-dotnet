#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Bayesian/Axiotypic.Bayesian.csproj
#:include Schedule.cs
#:include Generator.cs
#:include Candidates.cs
#:include Experiments.cs
#:include Report.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Bayesian.Samples.Simulations;

[SuppressMessage("Maintainability", "CA1515", Justification = "The paired F# script references this app to supply its own models.")]
public static class SimulationExample
{
    private static void Main(string[] args) => Print(args.Contains("--full"), Candidates.Rate, Candidates.Tutoring);

    public static void Print(bool full, Func<int, int, bool, bool, Model> rate,
        Func<int[], int[], bool, Model> tutoring)
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += Cancel;
        try
        {
            var results = Experiments.Run(full, rate, tutoring, cancellation.Token);
            Console.Write(Report.Format(results, full));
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
