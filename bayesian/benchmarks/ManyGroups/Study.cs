#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../NutsComparison/Machine.cs
#:include Models.cs
#:include Profile.cs
#:include Fits.cs
#:include StepCurve.cs
#:include ../NutsComparison/Counter.cs
#:include WarmupTrial.cs
#:include Report.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Bayesian.Sampling;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
switch (args)
{
    case ["data", var folder]:
        Directory.CreateDirectory(folder);
        foreach (var name in Problem.Names)
        {
            foreach (var size in Problem.Sizes)
            {
                Fits.WriteData(Problem.Create(name, size), Path.Combine(folder, $"{name}-{size}.json"));
            }
        }

        return 0;
    case ["profile", var output]:
        ProfileAll(output);
        return 0;
    case ["fit", var output, var name, var size, var form, var mode, var seeds, var warmup, var draws, .. var rest] when rest is [] or ["again"]:
        // A shorter warm-up has a shorter final window, and the trial steps start from 100 draws of their own.
        if (Whole(warmup) < 150 || Whole(draws) < 100)
        {
            Console.Error.WriteLine("A fit needs at least 150 warm-up iterations and 100 draws.");
            return 2;
        }

        // A discarded short run lets the JIT compile the sampler before the first clock starts.
        _ = NutsSampler.Sample(Problem.Create(name, 1_000, form).Target, new NutsOptions(0) { Chains = 4, Warmup = 60, Draws = 20 });
        foreach (var seed in Seeds(seeds))
        {
            Fits.Run(output, Problem.Create(name, Whole(size), form), Enum.Parse<MassAdaptationMode>(mode), seed, Whole(warmup),
                Whole(draws), rest is not []);
        }

        return 0;
    case ["warmup", var output, var name, var size, var seeds, var warmup, var draws]:
        _ = NutsSampler.Sample(Problem.Create(name, 1_000).Target, new NutsOptions(0) { Chains = 4, Warmup = 60, Draws = 20 });
        foreach (var seed in Seeds(seeds))
        {
            WarmupTrial.Run(output, Problem.Create(name, Whole(size)), fromGradient: false, seed, Whole(warmup), Whole(draws));
            WarmupTrial.Run(output, Problem.Create(name, Whole(size)), fromGradient: true, seed, Whole(warmup), Whole(draws));
        }

        return 0;
    case ["spread", var output]:
        SpreadAll(output);
        return 0;
    case ["report", var gradients, var fits]:
        Report.Write(gradients, fits);
        return 0;
    case ["score", var output, var folder, .. var files]:
        foreach (var file in files)
        {
            Fits.Score(output, folder, file);
        }

        return 0;
    default:
        Console.Error.WriteLine("""
            Usage: Study.cs data <folder>
                   Study.cs profile <output.jsonl>
                   Study.cs fit <output.jsonl> <model> <size> <form> <mass> <first seed-last seed> <warmup> <draws> [again]
                   Study.cs warmup <output.jsonl> <model> <size> <first seed-last seed> <warmup> <draws>
                   Study.cs spread <output.jsonl>
                   Study.cs report <gradients.jsonl> <fits.jsonl>
                   Study.cs score <output.jsonl> <folder> <fit.json> ...
            """);
        return 2;
}

static int Whole(string text) => int.Parse(text, CultureInfo.InvariantCulture);

static IEnumerable<ulong> Seeds(string range)
{
    var ends = range.Split('-').Select(ulong.Parse).ToArray();
    for (var seed = ends[0]; seed <= ends[^1]; seed++)
    {
        yield return seed;
    }
}

// Gives the standard deviation of each shared coordinate if every other coordinate were known, from the second derivative at the
// typical position. The report compares it with the posterior standard deviation.
static void SpreadAll(string output)
{
    foreach (var (name, forms) in new[] { ("growth", new[] { "standard", "whole curve", "means", "mixed" }), ("linear", ["standard"]), ("items", ["standard", "item means"]) })
    {
        foreach (var size in Problem.Sizes)
        {
            foreach (var form in forms)
            {
                var problem = Problem.Create(name, size, form);
                Append(output, new
                {
                    Kind = "spread",
                    Model = name,
                    Form = form,
                    Coordinates = problem.Target.CoordinateCount,
                    Given = problem.Shared.ToDictionary(entry => entry.Name, entry => Given(problem, entry.Coordinate)),
                });
            }
        }
    }

    static double Given(Problem problem, int j)
    {
        const double Distance = 1e-4;
        double[] position = [.. problem.Typical];
        var gradient = new double[position.Length];
        double At(double value)
        {
            position[j] = value;
            _ = problem.Target.Evaluate(position, gradient);
            return gradient[j];
        }

        var center = problem.Typical[j];
        return 1 / Math.Sqrt((At(center - Distance) - At(center + Distance)) / (2 * Distance));
    }
}

// Alternates the library's own evaluation with the profiled one, so that both see the same machine.
static void ProfileAll(string output)
{
    foreach (var name in Problem.Names)
    {
        foreach (var size in Problem.Sizes)
        {
            var problem = Problem.Create(name, size);
            var model = problem.Target;
            var profile = new Profile(model);
            var gradient = new double[model.CoordinateCount];
            var check = new double[model.CoordinateCount];
            var workspace = new double[model.WorkspaceLength];
            var value = model.Evaluate(problem.Typical, gradient, workspace);
            _ = profile.Measure(problem.Typical, check, 1, out var profiled);
            if (value != profiled || !gradient.AsSpan().SequenceEqual(check))
            {
                throw new InvalidOperationException($"The profile of {name} {size} gives another density or gradient.");
            }

            // The first second lets the JIT finish. A batch takes about 50 ms.
            var batch = Math.Max(1, (int)(0.05 / Seconds(1_000, 1)));
            _ = Seconds(batch, 20);
            _ = profile.Measure(problem.Typical, check, batch * 10, out _);
            const int Batches = 15;
            var plain = new double[Batches];
            var parts = new (double Forward, double Backward)[Batches][];
            for (var i = 0; i < Batches; i++)
            {
                plain[i] = 1e6 * Seconds(batch, 1);
                parts[i] = profile.Measure(problem.Typical, check, batch, out _);
            }

            var median = Median(plain);
            var rows = profile.Labels.Select((label, i) => (Label: label, Forward: Median([.. parts.Select(p => p[i].Forward)]),
                    Backward: Median([.. parts.Select(p => p[i].Backward)])))
                .GroupBy(row => row.Label, (label, all) => all.ToArray() is var list
                    ? new { Operation = label, Count = list.Length, Forward = list.Sum(r => r.Forward), Backward = list.Sum(r => r.Backward) }
                    : null!)
                .OrderByDescending(row => row.Forward + row.Backward).ToArray();
            var total = rows.Sum(row => row.Forward + row.Backward);
            Append(output, new
            {
                Kind = "profile",
                Model = name,
                Coordinates = model.CoordinateCount,
                Rows = problem.Data.Group.Length,
                Machine = Machine.Read(),
                Evaluate = median,
                EvaluateRange = new[] { plain.Min(), plain.Max() },
                Profiled = total,
                Value = value,
                GradientNorm = Math.Sqrt(gradient.Sum(g => g * g)),
                Operations = rows,
            });
            Console.WriteLine($"{name} {model.CoordinateCount}: {median:F1} µs per gradient ({plain.Min():F1}-{plain.Max():F1}), {total:F1} µs in the profile");
            foreach (var row in rows.Take(7))
            {
                Console.WriteLine($"  {row.Operation,-34} {row.Forward,9:F1} {row.Backward,9:F1} {(row.Forward + row.Backward) / total,7:P1}");
            }

            double Seconds(int count, int repeats)
            {
                var start = Stopwatch.GetTimestamp();
                for (var i = 0; i < count * repeats; i++)
                {
                    model.Evaluate(problem.Typical, gradient, workspace);
                }

                return Stopwatch.GetElapsedTime(start).TotalSeconds / (count * repeats);
            }
        }
    }
}

static double Median(double[] values)
{
    Array.Sort(values);
    return values[values.Length / 2];
}

static void Append(string output, object row) => File.AppendAllText(output, JsonSerializer.Serialize(row, Fits.Json) + "\n");
