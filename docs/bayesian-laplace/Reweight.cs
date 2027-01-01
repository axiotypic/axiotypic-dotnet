// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using LaplaceTrial;

namespace LogisticComparison;

// The experiment in reweight.md. It repeats the trial with draws from the same Gaussian, weighted by the density of the model.
//
// These rules were fixed before the first comparison. The limits on the mean, the interval and both tails are those of
// Trial.cs. Reweighting is worth another look if both of these hold:
//   1. With 64,000 draws, at least 95% of the sets without a warning from the weights meet all four limits.
//   2. With 2,000 draws, the median speedup over NUTS through the mean probabilities is at least 3 in every timed case. Both
//      methods may use four workers.
internal sealed partial class Logistic
{
    // The timed runs of both methods keep 2,000 draws. At that number the standard error of a 1% tail is 0.22 points and its
    // limit is 0.2, so the rule on accuracy uses more. In the first comparison many sets still missed the
    // limit for the 1% tail with 64,000. The follow-up in "more" was added after that, and no rule depends on it.
    private const int FewDraws = 2000;
    private const int ManyDraws = 64_000;
    private const int MostDraws = 1_024_000;
    private static readonly int[] s_drawCounts = [FewDraws, ManyDraws, MostDraws];
    private const int WeightSeed = 20261231;
    private const double QuietShare = 0.95;
    private const double SpeedTarget = 3;

    internal static void Reweight(string[] args)
    {
        switch (args)
        {
            case ["exact"]:
                ReweightExact();
                break;
            case ["sizes"]:
                ReweightSizes();
                break;
            case ["accuracy"]:
                ReweightAccuracy(Settings(), [FewDraws, ManyDraws], warmup: 500, FewDraws);
                break;
            case ["accuracy", var scenario, var prior, var rows]:
                ReweightAccuracy([(scenario, prior, int.Parse(rows, CultureInfo.InvariantCulture))], [FewDraws, ManyDraws],
                    warmup: 500, FewDraws);
                break;
            case ["more"]:
                // An independent NUTS run as long as the reference shows whether the limits are within reach.
                string[] hard = ["uncommon", "rare", "overlap", "near"];
                ReweightAccuracy(hard.Select(name => (name, "base", TestRows)), [ManyDraws, MostDraws], warmup: 1000, ManyDraws);
                break;
            case ["times", .. var cases]:
                ReweightTimes(cases.Length == 0 ? ["large", .. s_trialCases, "groups"] : cases);
                break;
            case ["audit"]:
                AuditWeights();
                break;
            default:
                throw new ArgumentException("Use exact, sizes, accuracy [<case> <prior> <rows>], more, times [cases] or audit.",
                    nameof(args));
        }
    }

    private static string Checked(LaplaceWeights weights) => string.Create(CultureInfo.InvariantCulture,
        $"{weights.Check.Value:G6},{weights.EffectiveDraws:F0},{Bit(weights.Check.Warns)}");

    // Exact answers, as in the trial.
    private static void ReweightExact()
    {
        Header("family", "setting", "dimensions", "draws", "mean_gap", "endpoint_gap", "tail_gap_5", "tail_gap_1", "pareto_k",
            "effective_draws", "warning");
        foreach (var exact in ExactModels())
        {
            var fit = LaplaceFit.TryFit(exact.Model).RequireFit();
            foreach (var count in new[] { FewDraws, ManyDraws })
            {
                var draws = fit.Draw(count, WeightSeed);
                var weights = fit.Weigh(draws, workers: 4);
                double[] values = [.. Enumerable.Range(0, count).Select(i => Sigmoid(Dot(exact.Axis, draws.Position(i))))];
                var gaps = exact.Gaps(weights.Mean(values), weights.Quantiles(values));
                Console.WriteLine($"{exact.Family},{exact.Setting},{exact.Dimensions},{count},{Joined(gaps)},{Checked(weights)}");
            }
        }
    }

    private static string Joined(double[] values) =>
        string.Join(',', values.Select(x => x.ToString("G6", CultureInfo.InvariantCulture)));

    // Separate probabilities, each with the same data. More of them change no answer, only the weights.
    private static void ReweightSizes()
    {
        Header("setting", "coordinates", "method", "mean_gap", "endpoint_gap", "tail_gap_5", "tail_gap_1", "pareto_k",
            "effective_draws", "warning");
        foreach (var (k, n) in new[] { (30, 2000), (6, 9), (0, 9) })
        {
            var exact = ExactProbability("sizes", $"{k}/{n}", k + 1, n - k + 1);
            foreach (var d in new[] { 1, 2, 5, 10, 20, 50, 100 })
            {
                var model = new Model();
                model.Parameter("p", new Beta(k + 1, n - k + 1), new Dimension("item", d));
                var fit = LaplaceFit.TryFit(model.Compile()).RequireFit();
                var draws = fit.Draw(ManyDraws, WeightSeed);
                var weights = fit.Weigh(draws, workers: 4);
                Line("laplace", j =>
                {
                    var axis = new double[d];
                    axis[j] = 1;
                    var (center, sd) = fit.Project(axis);
                    return exact.Gaps(LogisticPredictions.Mean(center, sd),
                        p => Sigmoid(center + (sd * NormalDistribution.Standard.Quantile(p))));
                }, ",,");
                Line("weighted", j =>
                {
                    var values = draws.Values("p", j);
                    return exact.Gaps(weights.Mean(values), weights.Quantiles(values));
                }, Checked(weights));

                // The average over the probabilities.
                void Line(string method, Func<int, double[]> gaps, string check)
                {
                    var all = Enumerable.Range(0, d).Select(gaps).ToArray();
                    Console.WriteLine($"{exact.Setting},{d},{method}," +
                        $"{Joined([.. Enumerable.Range(0, 4).Select(i => all.Average(row => row[i]))])},{check}");
                }
            }
        }
    }

    private static void ReweightAccuracy(IEnumerable<(string Case, string Prior, int Rows)> settings, int[] counts, int warmup,
        int nutsDraws)
    {
        Header("case", "prior", "rows", "data_seed", "population", "method", "mean_absolute_gap", "maximum_absolute_gap",
            "p95_endpoint_gap", "p95_tail_gap_5", "p95_tail_gap_1", "pareto_k", "effective_draws", "warning");
        foreach (var (name, prior, rows) in settings)
        {
            foreach (var (model, seed) in Datasets(name, prior, rows))
            {
                model.ScoreWeights(name, prior, rows, seed, counts, warmup, nutsDraws);
            }
        }
    }

    private void ScoreWeights(string scenario, string prior, int rows, int seed, int[] counts, int warmup, int nutsDraws)
    {
        var fit = LaplaceFit.TryFit(_target).RequireFit();
        var reference = new double[4 * ReferenceDraws * _columns];
        TrialReference().Sample.CopyDrawsTo(new TensorSpan<double>(reference, [4, ReferenceDraws, _columns]));
        // A second NUTS run, to show what a number of draws can achieve.
        var nuts = new double[nutsDraws * _columns];
        NutsSampler.Sample(_target, new NutsOptions((ulong)seed)
        {
            Chains = 4,
            Warmup = warmup,
            Draws = nutsDraws / 4,
            MaxDegreeOfParallelism = 4,
            TargetAcceptance = _groups ? 0.99 : 0.8,
        }).CopyDrawsTo(new TensorSpan<double>(nuts, [4, nutsDraws / 4, _columns]));
        var weighted = Array.ConvertAll(counts, count =>
        {
            var draws = fit.Draw(count, WeightSeed + Array.IndexOf(s_drawCounts, count));
            return (Draws: draws, Weights: fit.Weigh(draws, workers: 4));
        });
        string[] methods = ["laplace", .. counts.Select(count => $"weighted {count}"), $"nuts {nutsDraws}"];
        string[] checks = [",,", .. weighted.Select(w => Checked(w.Weights)), ",,"];
        foreach (var (population, design) in _groups ? [("same", [])] : Populations(scenario))
        {
            Answer gaussian = _groups ? Unweighted(fit.Draw(262_144, 20261228).Positions.ToArray()) : row =>
            {
                var (center, sd) = fit.Project(design.AsSpan(row * _columns, _columns));
                return (LogisticPredictions.Mean(center, sd), p => center + (sd * NormalDistribution.Standard.Quantile(p)));
            };
            var (result, _, gaps) = Compare(_groups ? s_trials.Length : TestRows, 4 * ReferenceDraws,
                (row, i) => LogOdds(design, row, Position(reference, i)),
                [gaussian, .. weighted.Select(w => Weighted(w.Draws, w.Weights)), Unweighted(nuts)]);
            SaveReference(result, scenario, prior, rows, seed, population);
            for (var i = 0; i < methods.Length; i++)
            {
                Console.WriteLine($"{scenario},{prior},{rows},{seed},{population},{methods[i]},{gaps[i]},{checks[i]}");
            }

            Answer Weighted(LaplaceDraws draws, LaplaceWeights weights) => row =>
            {
                double[] values = [.. Enumerable.Range(0, draws.Count).Select(i => LogOdds(design, row, draws.Position(i)))];
                return (weights.Mean(Array.ConvertAll(values, Sigmoid)), weights.Quantiles(values));
            };

            Answer Unweighted(double[] positions) => row =>
            {
                double[] values = [.. Enumerable.Range(0, positions.Length / _columns)
                    .Select(i => LogOdds(design, row, Position(positions, i)))];
                Array.Sort(values);
                return (values.Average(Sigmoid), p => Quantile(values, p));
            };
        }
    }

    private ReadOnlySpan<double> Position(double[] positions, int draw) => positions.AsSpan(draw * _columns, _columns);

    private double LogOdds(double[] design, int row, ReadOnlySpan<double> position) =>
        _groups ? GroupLogOdds(position, row) : Dot(design.AsSpan(row * _columns, _columns), position);

    // Cumulative times through the weights, the mean probabilities and the 90% intervals.
    private (Prediction Prediction, double Weights, double Means, double Intervals, double K) TimeWeights(int seed, int workers)
    {
        var start = Stopwatch.GetTimestamp();
        var fit = LaplaceFit.TryFit(_target).RequireFit();
        var draws = fit.Draw(FewDraws, seed + 1000);
        var weights = fit.Weigh(draws, workers);
        var weighed = Stopwatch.GetTimestamp();
        var rows = _groups ? s_trials.Length : TestRows;
        var result = new Prediction(rows);
        var probabilities = new double[rows * draws.Count];
        for (var row = 0; row < rows; row++)
        {
            var values = probabilities.AsSpan(row * draws.Count, draws.Count);
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = Sigmoid(LogOdds(_test, row, draws.Position(i)));
            }

            result.Means[row] = weights.Mean(values);
        }

        var means = Stopwatch.GetTimestamp();
        for (var row = 0; row < rows; row++)
        {
            var quantile = weights.Quantiles(probabilities.AsSpan(row * draws.Count, draws.Count));
            (result.Bounds[2 * row], result.Bounds[(2 * row) + 1]) = (quantile(0.05), quantile(0.95));
        }

        var end = Stopwatch.GetTimestamp();
        double Ms(long stop) => Stopwatch.GetElapsedTime(start, stop).TotalMilliseconds;
        return (result, Ms(weighed), Ms(means), Ms(end), weights.Check.Value);
    }

    // NUTS runs its four chains at once. The weights take one worker, as in the trial, and then four.
    private static void ReweightTimes(string[] cases)
    {
        Header("case", "seed", "nuts_means_ms", "nuts_intervals_ms", "one_weights_ms", "one_means_ms", "one_intervals_ms",
            "four_weights_ms", "four_means_ms", "four_intervals_ms", "nuts_mean_gap", "nuts_endpoint_gap", "weighted_mean_gap",
            "weighted_endpoint_gap", "pareto_k");
        foreach (var name in cases)
        {
            var (model, rows) = name switch
            {
                "groups" => (new Logistic(), 0),
                "large" => (new Logistic(4096, 11), 4096),
                _ => (new Logistic(TestRows, 6, name), TestRows),
            };
            var reference = new Prediction(model._groups ? s_trials.Length : TestRows);
            foreach (var (row, line) in File.ReadLines(ReferencePath(name, rows)).Index())
            {
                var fields = Array.ConvertAll(line.Split(','), field => double.Parse(field, CultureInfo.InvariantCulture));
                (reference.Means[row], reference.Bounds[2 * row], reference.Bounds[(2 * row) + 1]) = (fields[0], fields[1], fields[2]);
            }

            // Both methods predict only the eight observed groups.
            Run Nuts(int seed) => model.Measure(false, 4, 500, 500, seed, newGroup: false);

            // Let the JIT finish both methods before the paired runs.
            foreach (var warm in new Action[] { () => Nuts(2), () => model.TimeWeights(2, 1), () => model.TimeWeights(2, 4) })
            {
                var start = Stopwatch.GetTimestamp();
                do
                {
                    warm();
                }
                while (Stopwatch.GetElapsedTime(start).TotalSeconds < 1.5);
            }

            for (var seed = 3; seed <= 10; seed++)
            {
                var first = seed % 2 == 0 ? null : Nuts(seed);
                var one = model.TimeWeights(seed, 1);
                var four = model.TimeWeights(seed, 4);
                var nuts = first ?? Nuts(seed);
                var nutsScores = model.Scores(nuts.Prediction, reference);
                var scores = model.Scores(four.Prediction, reference);
                Console.WriteLine($"{name},{seed},{nuts.MeansMs:F4},{nuts.IntervalsMs:F4},{one.Weights:F4},{one.Means:F4}," +
                    $"{one.Intervals:F4},{four.Weights:F4},{four.Means:F4},{four.Intervals:F4},{nutsScores[0]:G6}," +
                    $"{nutsScores[2]:G6},{scores[0]:G6},{scores[2]:G6},{four.K:G6}");
            }
        }
    }

    // Count from the archived files. A set is one group of rows that one fit predicts.
    private static void AuditWeights()
    {
        static string[][] Read(string file) => [.. File.ReadLines(Path.Combine("docs", "bayesian-laplace", file)).Skip(1)
            .Select(line => line.Split(','))];
        static double Value(string field) => double.Parse(field, CultureInfo.InvariantCulture);
        static bool MeanMet(string[] r, int first) => Value(r[first]) < MeanLimit;
        static string Counts(IEnumerable<string[]> rows, Func<string[], bool> main, Func<string[], double> five, Func<string[], double> one)
        {
            var all = rows.ToArray();
            return $"{all.Length} sets: mean and interval {all.Count(main)}, 5% tail {all.Count(r => five(r) < TailFraction * s_tails[0])}, " +
                $"1% tail {all.Count(r => one(r) < TailFraction * s_tails[1])}, all four {all.Count(r => main(r) &&
                    !TailWrong([five(r), one(r)]))}";
        }

        static bool Main(string[] r) => MeanMet(r, 6) && Value(r[8]) < EndpointLimit;
        static string Count(IEnumerable<string[]> rows) => Counts(rows, Main, r => Value(r[9]), r => Value(r[10]));
        static bool Met(string[] r) => Main(r) && !TailWrong([Value(r[9]), Value(r[10])]);

        var scores = Read("reweight-scores.csv");

        // The Laplace answers are the same as in the trial, but the library has changed how NUTS samples the references.
        var trial = Read("trial-scores.csv").ToDictionary(r => (r[0], r[1], r[2], r[3], r[5]));
        var laplace = scores.Where(r => r[5] == "laplace").ToArray();
        Console.WriteLine($"Laplace against the trial: {laplace.Length} of {trial.Count} sets, largest difference in any gap " +
            $"{laplace.Max(r => Enumerable.Range(0, 5).Max(i => Math.Abs(Value(r[6 + i]) -
                Value(trial[(r[0], r[1], r[2], r[3], r[4])][7 + i])))):G3}");
        var regressions = scores.Where(r => r[0] != "groups").ToArray();
        foreach (var method in regressions.GroupBy(r => r[5]))
        {
            Console.WriteLine($"{method.Key}, {Count(method)}; largest gap at one row {100 * method.Max(r => Value(r[7])):F2} points, " +
                $"sets with a row at 0.2 points or more {method.Count(r => Value(r[7]) >= MeanLimit)}");
            if (!method.Key.StartsWith("weighted", StringComparison.Ordinal))
            {
                continue;
            }

            Console.WriteLine($"  quiet, {Count(method.Where(r => r[13] == "0"))}");
            Console.WriteLine($"  warned, {Count(method.Where(r => r[13] == "1"))}");
        }

        var quiet = regressions.Where(r => r[5] == $"weighted {ManyDraws}" && r[13] == "0").ToArray();
        Console.WriteLine($"Rule 1: {quiet.Count(Met)} of {quiet.Length} quiet sets meet all four, needed {QuietShare:P0}: " +
            $"{(quiet.Count(Met) >= QuietShare * quiet.Length ? "met" : "not met")}");

        foreach (var group in scores.Concat(Read("reweight-more.csv").Select(r => (string[])[$"more {r[0]}", .. r[1..]]))
            .GroupBy(r => (r[0], r[2], r[4], r[5])))
        {
            var k = group.First()[11].Length == 0 ? "" : $"; k {group.Min(r => Value(r[11])):F2} to {group.Max(r => Value(r[11])):F2}, " +
                $"effective {group.Min(r => Value(r[12]))} to {group.Max(r => Value(r[12]))}, warned {group.Count(r => r[13] == "1")}";
            Console.WriteLine($"{string.Join(' ', group.Key.Item1, group.Key.Item2, group.Key.Item3)}, {group.Key.Item4}, {Count(group)}; " +
                $"largest: mean {100 * group.Max(r => Value(r[6])):F3}, interval {100 * group.Max(r => Value(r[8])):F2}, " +
                $"5% tail {100 * group.Max(r => Value(r[9])):F2}, 1% tail {100 * group.Max(r => Value(r[10])):F2}{k}");
        }

        foreach (var group in Read("reweight-exact.csv").GroupBy(r => (r[0], r[3])))
        {
            Console.WriteLine($"Exact {group.Key.Item1}, {group.Key.Item2} draws, " +
                $"{Counts(group, r => MeanMet(r, 4) && Value(r[5]) < EndpointLimit, r => Value(r[6]), r => Value(r[7]))}; " +
                $"warned {group.Count(r => r[10] == "1")}, of the {group.Count(r => !Right(r))} wrong {group.Count(r => !Right(r) && r[10] == "1")}");
            static bool Right(string[] r) => MeanMet(r, 4) && Value(r[5]) < EndpointLimit && !TailWrong([Value(r[6]), Value(r[7])]);
        }

        // Medians over both processes. A speedup is the median of the paired ratios.
        var slowest = double.PositiveInfinity;
        foreach (var group in Read("reweight-times.csv").GroupBy(r => r[1]))
        {
            var runs = group.ToArray();
            double Middle(Func<string[], double> value) => Stats.Median<double>(runs.Select(value).ToArray());
            string Middles(params int[] columns) => string.Join(' ', columns.Select(c => $"{Middle(r => Value(r[c])):F1}"));
            string Ratio(int nuts, int weighted) => $"{Middle(r => Value(r[nuts]) / Value(r[weighted])):F1} " +
                $"(lowest {runs.Min(r => Value(r[nuts]) / Value(r[weighted])):F1})";
            slowest = Math.Min(slowest, Middle(r => Value(r[3]) / Value(r[9])));
            Console.WriteLine($"Times {group.Key}: NUTS {Middles(3, 4)}, " +
                $"one worker {Middles(5, 6, 7)}, " +
                $"four {Middles(8, 9, 10)}; speedup, one worker, " +
                $"means {Ratio(3, 6)}, intervals {Ratio(4, 7)}; four, means {Ratio(3, 9)}, intervals {Ratio(4, 10)}; " +
                $"mean and interval met by NUTS {runs.Count(r => Value(r[11]) < MeanLimit && Value(r[12]) < EndpointLimit)}, " +
                $"weighted {runs.Count(r => Value(r[13]) < MeanLimit && Value(r[14]) < EndpointLimit)} of {runs.Length}");
        }

        Console.WriteLine($"Rule 2: the smallest median speedup with four workers is {slowest:F1}, needed {SpeedTarget}: " +
            $"{(slowest >= SpeedTarget ? "met" : "not met")}");
    }
}
