#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../ManyGroups/Models.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Comparison;
using static Axiotypic.Statistics.Bayesian.Functions;

// Times the gradient of each model and writes its values, so that two builds of the library can be compared.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
switch (args)
{
    case ["time", var output, .. var names]:
        var cases = Cases(names).ToArray();
        // Every kernel must reach its final compiled form before the first clock starts.
        for (var repeat = 0; repeat < 2; repeat++)
        {
            foreach (var (_, target, position) in cases)
            {
                Warm(target, position);
            }
        }

        foreach (var (name, target, position) in cases)
        {
            File.AppendAllText(output, $"{name}\t{Time(target, position):R}\n");
        }

        return 0;
    case ["values", var output]:
        using (var writer = new BinaryWriter(File.Create(output)))
        {
            foreach (var (name, target, position) in Cases([]))
            {
                foreach (var shift in new[] { 0.0, 0.1, -0.2 })
                {
                    double[] moved = [.. position.Select((value, i) => value + (shift * ((i % 3) - 1)))];
                    var gradient = new double[moved.Length];
                    var density = target.Evaluate(moved, gradient);
                    writer.Write($"{name}, shift {shift}");
                    writer.Write(gradient.Length);
                    writer.Write(density);
                    Array.ForEach(gradient, writer.Write);
                }
            }
        }

        return 0;
    case ["compare", var before, var after]:
        return Compare(before, after) ? 0 : 1;
    case ["summary", var before, var after]:
        Summarize(before, after);
        return 0;
    default:
        Console.Error.WriteLine("""
            Usage: Gradients.cs time <times.tsv> [<first letters of a model> ...]
                   Gradients.cs summary <times before.tsv> <times after.tsv>
                   Gradients.cs values <values.bin>
                   Gradients.cs compare <values before.bin> <values after.bin>
            """);
        return 2;
}

// The three models of the study, and those of GradientBenchmarks at a size on each side of the limit for blocks.
static IEnumerable<(string Name, CompiledModel Target, double[] Position)> Cases(string[] names)
{
    foreach (var name in Problem.Names.Order(StringComparer.Ordinal).Reverse())
    {
        foreach (var size in Problem.Sizes.Where(_ => Wanted(name)))
        {
            var problem = Problem.Create(name, size);
            yield return ($"{name} {size}", problem.Target, problem.Typical);
        }
    }

    foreach (var name in new[] { "logistic", "groups", "counts" })
    {
        foreach (var rows in new[] { 1_000, 4_096, 16_000 }.Where(_ => Wanted(name)))
        {
            var target = Regression(name, rows);
            yield return ($"{name} {rows}", target, [.. Enumerable.Range(0, target.CoordinateCount).Select(i => 0.05 * (i % 11))]);
        }
    }

    bool Wanted(string name) => names is [] || names.Any(start => name.StartsWith(start, StringComparison.Ordinal));
}

static void Warm(CompiledModel target, double[] position)
{
    var gradient = new double[position.Length];
    for (var start = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(start).TotalSeconds < 0.3;)
    {
        _ = target.Evaluate(position, gradient);
    }
}

// Returns the microseconds of one density and its gradient, as the median of 15 batches of about 20 ms.
static double Time(CompiledModel target, double[] position)
{
    var gradient = new double[position.Length];
    var workspace = new double[target.WorkspaceLength];
    var batch = Math.Max(1, (int)(0.02 / Seconds(20)));
    double[] times = [.. Enumerable.Range(0, 15).Select(_ => 1e6 * Seconds(batch)).Order()];
    return times[times.Length / 2];

    double Seconds(int count)
    {
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < count; i++)
        {
            _ = target.Evaluate(position, gradient, workspace);
        }

        return Stopwatch.GetElapsedTime(start).TotalSeconds / count;
    }
}

// Each file can hold several runs. The table gives the median of their times, so alternate the runs of the two builds.
static void Summarize(string before, string after)
{
    var second = Read(after).ToDictionary();
    Console.WriteLine("| Model | Before (µs) | After (µs) | Before / after | Lowest and highest ratio of a pair of runs |");
    Console.WriteLine("| --- | ---: | ---: | ---: | --- |");
    foreach (var (name, times) in Read(before))
    {
        if (second.TryGetValue(name, out var others))
        {
            double[] ratios = [.. times.Zip(others, (x, y) => x / y).Order()];
            var (x, y) = (Median(times), Median(others));
            Console.WriteLine($"| {name} | {x:F1} | {y:F1} | {x / y:F2} | {ratios[0]:F2}–{ratios[^1]:F2} |");
        }
    }

    static IEnumerable<KeyValuePair<string, double[]>> Read(string file) => File.ReadLines(file)
        .Select(line => line.Split('\t')).GroupBy(line => line[0], line => double.Parse(line[1], CultureInfo.InvariantCulture))
        .Select(group => KeyValuePair.Create(group.Key, group.ToArray()));

    static double Median(double[] values)
    {
        double[] ordered = [.. values.Order()];
        return 0.5 * (ordered[(ordered.Length - 1) / 2] + ordered[ordered.Length / 2]);
    }
}

// Lists the largest relative differences. A derivative that nearly cancels can exceed the tolerance, and then needs a
// reference of higher precision.
static bool Compare(string before, string after)
{
    const double Tolerance = 1e-12;
    using var first = new BinaryReader(File.OpenRead(before));
    using var second = new BinaryReader(File.OpenRead(after));
    var all = true;
    while (first.BaseStream.Position < first.BaseStream.Length)
    {
        var name = first.ReadString();
        if (second.ReadString() != name)
        {
            throw new InvalidOperationException("The files hold different models.");
        }

        var (x, y) = (Values(first), Values(second));
        if (!x.Concat(y).All(double.IsFinite))
        {
            // Two builds that reject the same position agree on nothing that this could compare.
            all = false;
            Console.WriteLine($"{name}: a density or a derivative is not finite");
            continue;
        }

        double[] differences = [.. x.Zip(y, (a, b) => a == b ? 0 : Math.Abs(a - b) / Math.Abs(a))];
        var worst = Array.IndexOf(differences, differences.Max());
        all &= differences[worst] <= Tolerance;
        Console.WriteLine($"{name}: density {differences[0]:E1}, gradient {differences.Skip(1).Max():E1}, "
            + $"over the tolerance {differences.Count(d => d > Tolerance)}"
            + (differences[worst] > Tolerance ? $", worst at {worst - 1} with {x[worst]:R} and {y[worst]:R}" : ""));
    }

    return all;

    // The density comes first.
    static double[] Values(BinaryReader reader) =>
        [.. Enumerable.Range(0, reader.ReadInt32() + 1).Select(_ => reader.ReadDouble())];
}

// The models of GradientBenchmarks.
static CompiledModel Regression(string name, int rows)
{
    const int Coefficients = 11;
    var random = new Philox(3);
    var design = new double[rows * Coefficients];
    for (var i = 0; i < design.Length; i++)
    {
        design[i] = i % Coefficients == 0 ? 1 : (2 * random.NextDouble()) - 1;
    }

    var y = Expr.Constant([.. Enumerable.Range(0, rows).Select(_ => (double)random.NextInt32(0, 2))]);
    var model = new Model();
    var beta = model.Parameter("beta", new Normal(0, 2), new Dimension("coefficient", Coefficients));
    var eta = Dot(new ReadOnlyTensorSpan<double>(design, [rows, Coefficients]), beta);
    if (name == "groups")
    {
        var groups = rows / 10;
        var effect = model.FreeParameter("effect", new Dimension("group", groups));
        model.AddLogDensity(Sum(-0.5 * (effect * effect)));
        eta += Gather(effect, [.. Enumerable.Range(0, rows).Select(_ => random.NextInt32(0, groups))]);
    }

    model.AddLogDensity(Sum(name == "counts"
        ? LogGamma(y + Exp(eta)) - LogGamma(Exp(eta))
        : (y * LogLogistic(eta)) + ((1 - y) * Log1mLogistic(eta))));
    return model.Compile();
}
