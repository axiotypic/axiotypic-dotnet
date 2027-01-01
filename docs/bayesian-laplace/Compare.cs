#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Logistic.cs
#:include Stress.cs
#:include Screen.cs
#:include Quadrature.cs
#:include Tails.cs
#:include LaplaceFit.cs
#:include LaplaceWeights.cs
#:include AnalyticCases.cs
#:include Trial.cs
#:include Reweight.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian.Sampling;
using LogisticComparison;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["tails"])
{
    Logistic.Tails();
    return;
}

if (args is ["tails", "models"])
{
    Logistic.ModelTails();
    return;
}

if (args is ["trial", ..])
{
    Logistic.Trial(args[1..]);
    return;
}

if (args is ["reweight", ..])
{
    Logistic.Reweight(args[1..]);
    return;
}

if (args is ["screen"])
{
    Logistic.Screen();
    return;
}

if (args is ["quadrature"])
{
    Logistic.CheckScreen();
    return;
}

if (args is ["audit"])
{
    Logistic.AuditScreens();
    return;
}

if (args is ["nuts" or "laplace"])
{
    var result = new Logistic(4096, 11).Measure(args[0] == "laplace", 4, 500, 500, 3);
    Console.WriteLine($"{result.Prediction.Means.Sum():R} {result.Prediction.Bounds.Sum():R}");
    return;
}

Console.WriteLine($"Runtime {Environment.Version}, logical CPUs {Environment.ProcessorCount}");
if (args is ["stress", ..])
{
    Logistic.Stress(args[1..]);
    return;
}

if (args is ["fresh"])
{
    Report.Fresh();
    return;
}

foreach (var (rows, columns) in new[] { (4096, 11), (512, 6) })
{
    Console.WriteLine($"Rows {rows}, coefficients {columns}");
    var model = new Logistic(rows, columns);
    var integrated = model.Integrated(verify: true);
    var reference = model.Reference();
    Console.WriteLine($"Long NUTS {Report.Values(model.Scores(reference, reference))}");
    Console.WriteLine($"Integrated Gaussian {Report.Values(model.Scores(integrated, reference))}");
    Report.Compare(model, reference, 4, 500);
    Report.Compare(model, reference, 1, rows == 4096 ? 500 : 100);
    Report.TimeIntegration(model, integrated);
}

internal static class Report
{
    internal static string Values(IEnumerable<double> numbers) =>
        string.Join(" ", numbers.Select(x => x.ToString("G9", CultureInfo.InvariantCulture)));

    internal static double[] Diagnostics(NutsSample sample)
    {
        var fit = sample.ToPosterior();
        var summaries = fit.Summary();
        var steps = sample.Chains.Sum(c => c.Diagnostics.ToArray().Sum(d => d.LeapfrogSteps));
        return [sample.Chains.Sum(c => c.WarmupDivergences), fit.Divergences, fit.MaximumDepthHits, steps,
            summaries.Max(s => s.RankNormalizedRHat), summaries.Min(s => s.BulkEffectiveSampleSize),
            summaries.Min(s => s.TailEffectiveSampleSize), Enumerable.Range(0, fit.Chains).Min(fit.Ebfmi)];
    }

    internal static void Compare(Logistic model, Logistic.Prediction reference, int chains, int draws)
    {
        Console.WriteLine($"Chains {chains}, warmup and retained per chain {draws}");
        List<double[]> nuts = [];
        List<double[]> laplace = [];
        var diagnostics = chains > 1
            ? " warmup_div divergences depth_hits steps max_rhat min_bulk min_tail min_ebfmi" : "";
        Console.WriteLine($"Columns for {chains} chains  method seed fit_ms means_ms intervals_ms " +
            $"mae max_error p95_bounds log_loss brier{diagnostics}");
        foreach (var (seed, gaussian, run) in model.TimedPairs(chains, draws))
        {
            var stats = run.Sample is null || chains == 1 ? Array.Empty<double>() : Diagnostics(run.Sample);
            double[] result = [run.FitMs, run.MeansMs, run.IntervalsMs,
                .. model.Scores(run.Prediction, reference), .. stats];
            if (!result.All(double.IsFinite))
            {
                throw new InvalidOperationException("Nonfinite benchmark result.");
            }

            (gaussian ? laplace : nuts).Add(result);
            Console.WriteLine($"{(gaussian ? "Laplace" : "NUTS")} {seed} {Values(result)}");
            if (chains == 1 && run.Sample is not null && seed == 3)
            {
                var steps = run.Sample.Chains[0].Diagnostics.ToArray().Sum(d => d.LeapfrogSteps);
                Console.WriteLine($"Seed 3 retained steps {steps}");
            }
        }

        Console.WriteLine($"NUTS medians {Values(Medians(nuts))}");
        Console.WriteLine($"Laplace medians {Values(Medians(laplace))}");
        var ratios = nuts.Zip(laplace, (n, l) => new[] { n[0] / l[0], n[1] / l[1], n[2] / l[2] }).ToList();
        Console.WriteLine($"Paired speedup medians {Values(Medians(ratios))}");
    }

    private static IEnumerable<double> Medians(List<double[]> rows) =>
        Enumerable.Range(0, rows[0].Length)
            .Select(i => Stats.Median<double>(rows.Select(r => r[i]).ToArray()));

    internal static void TimeIntegration(Logistic model, Logistic.Prediction expected)
    {
        var start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < 1.5)
        {
            model.Integrated(verify: false);
        }

        var times = new double[8];
        for (var i = 0; i < times.Length; i++)
        {
            start = Stopwatch.GetTimestamp();
            var result = model.Integrated(verify: false);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (!expected.Means.SequenceEqual(result.Means) || !expected.Bounds.SequenceEqual(result.Bounds))
            {
                throw new InvalidOperationException("Gaussian integration changed between runs.");
            }
        }

        Console.WriteLine($"Integrated Gaussian median ms {Stats.Median<double>(times)}");
    }

    internal static void Fresh()
    {
        var path = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable.");
        var checks = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var round = 0; round < 6; round++)
        {
            foreach (var method in round % 2 == 0 ? new[] { "nuts", "laplace" } : new[] { "laplace", "nuts" })
            {
                var info = new ProcessStartInfo(path)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                };
                if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                {
                    info.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
                }

                info.ArgumentList.Add(method);
                var start = Stopwatch.GetTimestamp();
                using var child = Process.Start(info)
                    ?? throw new InvalidOperationException("Could not start benchmark.");
                var result = child.StandardOutput.ReadToEnd().Trim();
                child.WaitForExit();
                var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (child.ExitCode != 0 || result.Length == 0
                    || (checks.TryGetValue(method, out var prior) && prior != result))
                {
                    throw new InvalidOperationException($"Failed or inconsistent {method} launch.");
                }

                checks[method] = result;
                Console.WriteLine($"Fresh {method} {round} {elapsed:F3} {result}");
            }
        }
    }
}
