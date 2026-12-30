#!/usr/bin/env -S dotnet --
#:property PublishAot=false
#:project ../../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Published.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using RefitTest;

if (args is ["table", var results])
{
    Table.Write(results);
    return;
}

if (args is not [var command, var folder, var first, var count, .. var only])
{
    throw new ArgumentException("Give a command, the posteriordb folder, the first seed, how many seeds, and any names to keep.");
}

var data = new Published(folder);
var seeds = Enumerable.Range(int.Parse(first, CultureInfo.InvariantCulture), int.Parse(count, CultureInfo.InvariantCulture));
var pairs = data.Pairs().Where(p => only.Length == 0 || only.Contains(p.Set) || only.Contains(p.Model.Name) || only.Contains($"{p.Model.Name}@{p.Data.Name}")).ToArray();
var output = Console.Out;
switch (command)
{
    // The original fits alone.
    case "screen":
        output.WriteLine("set,model,data,seed,passed,rhat,divergences,depthHits,seconds");
        Work.Run(from p in pairs from seed in seeds select (p, seed), j =>
        {
            var clock = Stopwatch.StartNew();
            var fit = Work.Fit(j.p.Model.Build(j.p.Data.Y(j.seed)), new NutsOptions((ulong)(1000 + j.seed)));
            return FormattableString.Invariant($"{j.p.Set},{j.p.Model.Name},{j.p.Data.Name},{j.seed},{Work.Describe(fit)},{clock.Elapsed.TotalSeconds:F1}");
        }, j => $"{j.p.Set},{j.p.Model.Name},{j.p.Data.Name},{j.seed}");
        break;

    // How often do short fits to data from the model itself pass?
    case "calibrate":
        output.WriteLine("model,data,draws,seed,passed,rhat,divergences,depthHits");
        Work.Run(from p in pairs where p.Set != "other" from draws in Work.Lengths from seed in seeds select (p, draws, seed), j =>
            FormattableString.Invariant($"{j.p.Model.Name},{j.p.Data.Name},{j.draws},{j.seed},{Work.Describe(Work.Fit(j.p.Model.Build(Work.FromItself(j.p, j.seed)), Work.Options(j.draws, 1000 + j.seed)))}"),
            j => $"{j.p.Model.Name},{j.p.Data.Name},{j.draws},{j.seed}");
        break;

    // The test. After each failed fit, one fit of the same data and three of simulated data, all with other random numbers.
    case "refits":
        output.WriteLine("row,model,data,draws,seed,kind,index,passed,rhat,divergences,depthHits");
        Work.Run(from p in pairs from draws in Work.Rows(p) from seed in seeds select (p, draws, seed), Work.Refits,
            j => $"{(j.draws.Itself ? 3 : Row(j.p))},{j.p.Model.Name},{j.p.Data.Name},{j.draws.Draws},{j.seed}");
        break;

    // The means of a fit to each model's own data, to compare with the reference means of posteriordb.
    case "means":
        output.WriteLine("model,data,name,mean,standardError");
        Work.Run(pairs.Where(p => p.Set != "other"), p =>
        {
            var fit = Work.Fit(p.Model.Build(p.Data.Y(seeds.First())), new NutsOptions((ulong)seeds.First()));
            return string.Join('\n', fit.Quantities.Select(q => (q.Element, q.Variable, Summary: q.Variable.Summary(q.Element))).Select(q =>
                FormattableString.Invariant($"{p.Model.Name},{p.Data.Name},{q.Summary.Name.Replace(',', ';')},{q.Summary.Mean:G6},{q.Summary.MonteCarloStandardError:G3}")));
        }, p => p.Model.Name);
        break;

    default:
        throw new ArgumentException($"There is no command '{command}'.");
}

static int Row(Pair p) => p.Set == "other" ? 1 : 2;

namespace RefitTest
{
    /// <summary>Counts the results of each model. "Did not recur" means that at least two of three refits to simulated data passed.</summary>
    internal static class Table
    {
        internal static void Write(string path)
        {
            var lines = File.ReadLines(path).Skip(1).Select(l => l.Split(','));
            var fits = lines.GroupBy(c => (Row: c[0], Model: c[1], Data: c[2], Draws: c[3], Seed: c[4])).Select(g => (g.Key,
                Failed: !Passed(g.Single(c => c[5] == "original")), Again: g.Any(c => c[5] == "again" && Passed(c)), Simulated: g.Count(c => c[5] == "simulated" && Passed(c))));
            var output = Console.Out;
            output.WriteLine("row | model | data | draws | failed | second fit passed | simulated fits passed | did not recur | and second fit failed");
            foreach (var g in fits.GroupBy(f => (f.Key.Row, f.Key.Model, f.Key.Data, f.Key.Draws)))
            {
                var failed = g.Where(f => f.Failed).ToArray();
                output.WriteLine(string.Join(" | ", g.Key.Row, g.Key.Model, g.Key.Data, g.Key.Draws, $"{failed.Length} of {g.Count()}", failed.Count(f => f.Again),
                    $"{failed.Sum(f => f.Simulated)} of {3 * failed.Length}", failed.Count(f => f.Simulated >= 2), failed.Count(f => f.Simulated >= 2 && !f.Again)));
            }
        }

        private static bool Passed(string[] cells) => cells[7] == "1";
    }

    internal static class Work
    {
        internal static Posterior Fit(Model model, NutsOptions options) => model.Sample(options with { MaxDegreeOfParallelism = 1 });

        internal static readonly int[] Lengths = [1000, 500, 400, 300, 250, 200];

        // Short fits have as many warm-up steps as draws. The default has 500 and 1,000.
        internal static NutsOptions Options(int draws, int seed) => new((ulong)seed) { Draws = draws, Warmup = Math.Min(draws, 500) };

        internal static string Describe(Posterior fit) => FormattableString.Invariant(
            $"{(fit.CheckSampling().Passed ? 1 : 0)},{Largest(fit):G4},{fit.Divergences},{fit.MaximumDepthHits}");

        // The settings that the calibration chose, for models whose data come from themselves.
        internal static readonly Dictionary<string, int> NearLimit = new()
        {
            ["arK"] = 250,
            ["dugongs_model"] = 400,
            ["eight_schools_noncentered"] = 300,
            ["gp_regr"] = 300,
            ["logit_normal"] = 200,
            ["low_dim_gauss_mix"] = 300,
            ["near_starts"] = 400,
            ["one_center"] = 300,
            ["radon_partially_pooled_centered"] = 500,
            ["radon_variable_intercept_slope_noncentered"] = 500,
            ["year_centered"] = 200,
        };

        internal static IEnumerable<(bool Itself, int Draws)> Rows(Pair p) =>
            NearLimit.TryGetValue(p.Model.Name, out var near) && p.Set is not "other" ? near == 1000 ? [(true, 1000)] : [(true, 1000), (true, near)] : [(false, 1000)];

        private static readonly ConcurrentDictionary<string, Lazy<(Model Model, Posterior Fit)>> s_own = [];

        // Data from one draw of a fit that passed on the model's own data. The model suits them by design.
        internal static double[] FromItself(Pair p, int seed)
        {
            var (model, fit) = s_own.GetOrAdd(p.Model.Name, _ => new(() =>
            {
                var model = p.Model.Build(p.Data.Y(1));
                return Enumerable.Range(77, 10).Select(s => (model, Fit: Fit(model, new NutsOptions((ulong)s)))).First(f => f.Fit.CheckSampling().Passed);
            })).Value;
            return Simulate(p.Model, model, fit, seed % fit.Chains, seed * 37 % fit.Draws, p.Data.Y(1).Length, 500_000 + seed);
        }

        internal static double[] Simulate(Source source, Model model, Posterior fit, int chain, int draw, int length, int seed)
        {
            if (source.Make is { } make)
            {
                return make(fit.GetDraw(chain, draw), length, new Philox((ulong)seed));
            }

            var made = model.Simulate(fit, (ulong)seed)["y"];
            return [.. Enumerable.Range(0, made.Length).Select(e => made.Draws(e)[chain * fit.Draws + draw])];
        }

        internal static string Refits((Pair P, (bool Itself, int Draws) Setting, int Seed) job)
        {
            var (p, (itself, draws), seed) = job;
            var y = itself ? FromItself(p, seed) : p.Data.Y(seed);
            var model = p.Model.Build(y);
            var fit = Fit(model, Options(draws, 1000 + seed));
            var head = $"{(itself ? 3 : p.Set == "other" ? 1 : 2)},{p.Model.Name},{p.Data.Name},{draws},{seed}";
            var lines = new List<string> { $"{head},original,0,{Describe(fit)}" };
            if (!fit.CheckSampling().Passed)
            {
                lines.Add($"{head},again,1,{Describe(Fit(p.Model.Build(y), Options(draws, 101_000 + seed)))}");
                var means = Enumerable.Range(0, fit.Chains).Select(c => fit.Statistics(c).ToArray().Average(d => d.LogDensity)).ToArray();
                var best = Array.IndexOf(means, means.Max());
                for (var i = 1; i <= 3; i++)
                {
                    // Each dataset has its own draw, a third of the chain apart.
                    string result;
                    try
                    {
                        var made = Simulate(p.Model, model, fit, best, i * fit.Draws / 3 - 1, y.Length, 200_000 + 10_000 * i + seed);
                        result = Describe(Fit(p.Model.Build(made), Options(draws, 200_000 + 10_000 * i + seed)));
                    }
                    catch (Exception e) when (e is AggregateException or InvalidOperationException or ArithmeticException or ArgumentException)
                    {
                        // A sampler that stops with an error has not passed.
                        result = $"0,NaN,-1,-1";
                        Console.Error.WriteLine($"{head},{i}: {e.GetBaseException().Message}");
                    }

                    lines.Add($"{head},simulated,{i},{result}");
                }
            }

            return string.Join('\n', lines);
        }

        internal static double Largest(Posterior fit) =>
            fit.Quantities.Max(q => ChainDiagnostics.RankNormalizedRHat([.. Enumerable.Range(0, fit.Chains).Select(c => q.Draws().Skip(c * fit.Draws).Take(fit.Draws).ToArray())]));

        // Each fit uses one thread, so the fits run side by side.
        internal static void Run<T>(IEnumerable<T> jobs, Func<T, string> work, Func<T, string> name)
        {
            var all = jobs.ToArray();
            var gate = new Lock();
            Parallel.ForEach(Partitioner.Create(all, EnumerablePartitionerOptions.NoBuffering), job =>
            {
                string line;
                try
                {
                    line = work(job);
                }
                catch (Exception e) when (e is AggregateException or InvalidOperationException or ArithmeticException or ArgumentException)
                {
                    line = $"# {name(job)}: {e.GetBaseException().Message}".ReplaceLineEndings(" ");
                }

                lock (gate)
                {
                    Console.WriteLine(line);
                }
            });
        }
    }
}
