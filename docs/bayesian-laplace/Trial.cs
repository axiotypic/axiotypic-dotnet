// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using LaplaceTrial;

namespace LogisticComparison;

// The experiment in trial.md. Reference sampling, timing and the exact cases run in separate processes.
internal sealed partial class Logistic
{
    // These limits were fixed before the first comparison. The first two are those of README.md. The third is the rule of
    // tails.md, applied to the 95th percentile over predictions and sides because the reference is a sample here.
    private const double EndpointLimit = 0.01;
    private const double TailFraction = 0.2;
    private const int ReferenceDraws = 16_000;
    private const string ReferenceFolder = "artifacts/bayesian-laplace";
    private static readonly double[] s_tails = [0.05, 0.01];

    private static readonly string[] s_priors = ["tight", "base", "wide", "heavy"];
    private static readonly string[] s_trialCases =
        ["control", "moderate", "correlated", "uncommon", "rare", "overlap", "near"];

    private static readonly string[] s_largerCases = ["control", "moderate", "uncommon", "rare"];

    private static RealDistribution Prior(string name) => name switch
    {
        "tight" => new Normal(0, 0.5),
        "base" => new Normal(0, 2),
        "wide" => new Normal(0, 10),
        "heavy" => new StudentT(3, 0, 2.5),
        _ => throw new ArgumentException($"Unknown prior '{name}'.", nameof(name)),
    };

    internal static void Trial(string[] args)
    {
        switch (args)
        {
            case ["exact"]:
                ExactCases();
                break;
            case ["accuracy", var scenario, var prior, var rows]:
                Accuracy(scenario, prior, int.Parse(rows, CultureInfo.InvariantCulture));
                break;
            case ["accuracy"]:
                AllAccuracy();
                break;
            case ["times", .. var cases]:
                Times(cases.Length == 0 ? ["large", .. s_trialCases, "groups"] : cases);
                break;
            case ["starts"]:
                Starts();
                break;
            case ["joint"]:
                Joint();
                break;
            case ["audit"]:
                AuditTrial();
                break;
            default:
                throw new ArgumentException("Use exact, accuracy [<case> <prior> <rows>], times [cases], starts, joint or audit.",
                    nameof(args));
        }
    }

    // Predictions for rows like the training data and for rows that extend beyond them.
    private IEnumerable<(string Name, double[] Design)> Populations(string scenario)
    {
        yield return ("same", _test);
        yield return ("wide", Map((_, x) => 3 * x));
        if (scenario == "correlated")
        {
            // Recover the independent normal behind the third column, so that the two predictors move apart.
            yield return ("apart", Map((i, x) => i % _columns == 2
                ? (x - (0.99 * _test[i - 1])) / Math.Sqrt(1 - (0.99 * 0.99)) : x));
        }

        double[] Map(Func<int, double, double> change) =>
            [.. _test.Select((x, i) => i % _columns == 0 ? x : change(i, x))];
    }

    // The checks see the fit and the new predictors. They see no outcomes and no reference.
    private static LaplaceCheck[] Warnings(LaplaceFit fit, LogisticPredictions rows)
    {
        // Request the prediction that is least certain on the log odds scale. It costs no gradients to find.
        var largest = 0;
        var width = 0.0;
        for (var i = 0; i < rows.Count; i++)
        {
            var sd = fit.Project(rows.Row(i)).StandardDeviation;
            if (sd > width)
            {
                (largest, width) = (i, sd);
            }
        }

        return [fit.CheckSkew(rows.Evaluate, rows.Count), .. fit.CheckTails(rows.Direction(largest, fit.CoordinateCount))];
    }

    // The sampler settings of the longer runs in README.md with twice the retained draws, which steadies the 1% tails.
    private (NutsSample Sample, double[] Diagnostics, double Target) TrialReference()
    {
        foreach (var target in _groups ? [0.99] : new[] { 0.8, 0.95, 0.99 })
        {
            var sample = NutsSampler.Sample(_target, new NutsOptions(20261227)
            {
                Chains = 4,
                Warmup = 1000,
                Draws = ReferenceDraws,
                MaxDegreeOfParallelism = 4,
                TargetAcceptance = target,
            });
            var stats = Report.Diagnostics(sample);
            if (stats[1] == 0 && stats[2] == 0 && stats[4] < 1.01 && stats[5] >= 400 && stats[6] >= 400 && stats[7] > 0.3)
            {
                return (sample, stats, target);
            }
        }

        throw new InvalidOperationException("No reference passed its checks.");
    }

    private static void Header(params string[] columns) => Console.WriteLine(string.Join(',', columns));

    private static void AllAccuracy()
    {
        Header("case", "prior", "rows", "data_seed", "training_successes", "population", "failure", "mean_absolute_gap",
            "maximum_absolute_gap", "p95_endpoint_gap", "p95_tail_gap_5", "p95_tail_gap_1", "reference_halves",
            "skew", "width", "slope_rise", "skew_warning", "tail_warning", "divergences", "max_rank_rhat",
            "min_bulk_ess", "min_tail_ess", "target");
        foreach (var (name, prior, rows) in Settings())
        {
            Accuracy(name, prior, rows);
        }
    }

    private static IEnumerable<(string Case, string Prior, int Rows)> Settings()
    {
        yield return ("groups", "base", 0);
        foreach (var prior in s_priors)
        {
            yield return ("large", prior, 4096);
            foreach (var name in s_trialCases)
            {
                yield return (name, prior, TestRows);
            }
        }

        // Four times the data, to see how much support the approximation needs.
        foreach (var name in s_largerCases)
        {
            yield return (name, "base", 4 * TestRows);
        }
    }

    // The training size is part of the name. Every size predicts the same number of rows, so a mix-up would not show.
    private static string ReferencePath(string scenario, int trainingRows) =>
        Path.Combine(ReferenceFolder, $"{scenario}-{trainingRows}.csv");

    private static void Accuracy(string scenario, string prior, int rows)
    {
        foreach (var (model, seed) in Datasets(scenario, prior, rows))
        {
            model.Score(scenario, prior, rows, seed);
        }
    }

    private static IEnumerable<(Logistic Model, int Seed)> Datasets(string scenario, string prior, int rows)
    {
        var seeds = scenario is "large" or "groups" ? [3] : s_dataSeeds;
        foreach (var seed in seeds)
        {
            yield return (scenario switch
            {
                "groups" => new Logistic(),
                "large" => new Logistic(rows, 11, "control", seed, Prior(prior)),
                _ => new Logistic(rows, 6, scenario, seed, Prior(prior)),
            }, seed);
        }
    }

    private void Score(string scenario, string prior, int rows, int seed)
    {
        var attempt = LaplaceFit.TryFit(_target);
        var (sample, stats, target) = TrialReference();
        var draws = new double[4 * ReferenceDraws * _columns];
        sample.CopyDrawsTo(new TensorSpan<double>(draws, [4, ReferenceDraws, _columns]));
        var key = $"{scenario},{prior},{rows},{seed},{_hits}";
        var chains = $"{stats[1]:G9},{stats[4]:G9},{stats[5]:F0},{stats[6]:F0},{target}";
        if (attempt.Fit is not { } fit)
        {
            Console.WriteLine($"{key},,{attempt.Failure},,,,,,,,,,,,{chains}");
            return;
        }

        if (_groups)
        {
            var large = fit.Draw(262_144, 20261228);
            var skew = fit.CheckSkew(GroupRates, s_trials.Length);
            Line("same", [skew, .. fit.CheckTails()], s_trials.Length,
                (row, i) => GroupLogOdds(draws.AsSpan(i * _columns, _columns), row), row =>
                {
                    var values = new double[large.Count];
                    for (var i = 0; i < values.Length; i++)
                    {
                        values[i] = GroupLogOdds(large.Position(i), row);
                    }

                    Array.Sort(values);
                    return (values.Average(Sigmoid), p => Quantile(values, p));
                });
            return;
        }

        foreach (var (name, design) in Populations(scenario))
        {
            var predictions = new LogisticPredictions(design, _target.Parameters[0]);
            Line(name, Warnings(fit, predictions), predictions.Count,
                (row, i) => Dot(design.AsSpan(row * _columns, _columns), draws.AsSpan(i * _columns, _columns)), row =>
                {
                    var (center, sd) = fit.Project(predictions.Row(row));
                    return (LogisticPredictions.Mean(center, sd),
                        p => center + (sd * NormalDistribution.Standard.Quantile(p)));
                });
        }

        void Line(string population, LaplaceCheck[] checks, int count, Func<int, int, double> logOdds, Answer gaussian)
        {
            var (result, halves, gaps) = Compare(count, 4 * ReferenceDraws, logOdds, gaussian);
            SaveReference(result, scenario, prior, rows, seed, population);
            Console.WriteLine($"{key},{population},,{gaps[0]},{halves:G6}," +
                $"{string.Join(',', checks.Select(c => c.Value.ToString("G6", CultureInfo.InvariantCulture)))}," +
                $"{(checks[0].Warns ? 1 : 0)},{(checks[1..].Any(c => c.Warns) ? 1 : 0)},{chains}");
        }
    }

    // One method's mean probability at a row and the quantiles of its log odds.
    private delegate (double Mean, Func<double, double> Quantile) Answer(int row);

    /// <summary>How far one method is from the reference, over the rows of one set.</summary>
    /// <param name="Mean">The mean absolute gap in the mean probability.</param>
    /// <param name="Maximum">The largest absolute gap in a mean probability.</param>
    /// <param name="Endpoint">The 95th percentile of the gaps at both ends of the 90% intervals.</param>
    /// <param name="Tails">For each nominal tail, the 95th percentile of the gaps in the mass beyond it.</param>
    private sealed record Gaps(double Mean, double Maximum, double Endpoint, double[] Tails)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Mean:G6},{Maximum:G6},{Endpoint:G6},{Tails[0]:G6},{Tails[1]:G6}");
    }

    // Compare on the log odds scale where possible. The inverse logit keeps the order, so it keeps every tail mass.
    private static (Prediction Reference, double Halves, Gaps[] Gaps) Compare(int count, int referenceDraws,
        Func<int, int, double> logOdds, params Answer[] answers)
    {
        var result = new Prediction(count);
        var halves = new double[count];
        var means = Array.ConvertAll(answers, _ => new double[count]);
        var bounds = Array.ConvertAll(answers, _ => new double[2 * count]);
        var tails = Array.ConvertAll(answers, _ => Array.ConvertAll(s_tails, _ => new double[2 * count]));
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, row =>
        {
            var values = new double[referenceDraws];
            var sum = 0.0;
            var first = 0.0;
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = logOdds(row, i);
                sum += Sigmoid(values[i]);
                first = i == (values.Length / 2) - 1 ? sum : first;
            }

            Array.Sort(values);
            result.Means[row] = sum / values.Length;
            result.Bounds[2 * row] = Sigmoid(Quantile(values, 0.05));
            result.Bounds[(2 * row) + 1] = Sigmoid(Quantile(values, 0.95));
            halves[row] = Math.Abs(first - (sum - first)) / (values.Length / 2);
            for (var a = 0; a < answers.Length; a++)
            {
                var (mean, quantile) = answers[a](row);
                means[a][row] = Math.Abs(mean - result.Means[row]);
                for (var side = 0; side < 2; side++)
                {
                    var end = Sigmoid(quantile(side == 0 ? 0.05 : 0.95));
                    bounds[a][(2 * row) + side] = Math.Abs(end - result.Bounds[(2 * row) + side]);
                    for (var t = 0; t < s_tails.Length; t++)
                    {
                        var below = CountBelow(values, quantile(side == 0 ? s_tails[t] : 1 - s_tails[t]))
                            / (double)values.Length;
                        tails[a][t][(2 * row) + side] = Math.Abs((side == 0 ? below : 1 - below) - s_tails[t]);
                    }
                }
            }
        });

        double High(double[] gaps)
        {
            Array.Sort(gaps);
            return Quantile(gaps, 0.95);
        }

        return (result, halves.Average(), [.. answers.Select((_, a) =>
            new Gaps(means[a].Average(), means[a].Max(), High(bounds[a]), Array.ConvertAll(tails[a], High)))]);
    }

    // The timing commands read these, so that sampling a reference never overlaps with a timed run.
    private static void SaveReference(Prediction reference, string scenario, string prior, int rows, int seed, string population)
    {
        if (prior == "base" && population == "same" && seed == 3 && rows is 512 or 4096 or 0)
        {
            Directory.CreateDirectory(ReferenceFolder);
            File.WriteAllLines(ReferencePath(scenario, rows), Enumerable.Range(0, reference.Means.Length).Select(i =>
                $"{reference.Means[i]:R},{reference.Bounds[2 * i]:R},{reference.Bounds[(2 * i) + 1]:R}"));
        }
    }

    // The number of sorted values below a limit.
    private static int CountBelow(double[] sorted, double limit)
    {
        var index = Array.BinarySearch(sorted, limit);
        return index < 0 ? ~index : index;
    }

    private static double GroupLogOdds(ReadOnlySpan<double> point, int group) =>
        point[0] + (Math.Exp(point[1]) * point[group + 2]);

    private static void GroupRates(ReadOnlySpan<double> point, Span<double> rates)
    {
        for (var g = 0; g < rates.Length; g++)
        {
            rates[g] = Sigmoid(GroupLogOdds(point, g));
        }
    }

    // Cumulative times through the fit, the checks, the mean probabilities and the 90% intervals.
    private sealed record Timed(Prediction Prediction, double Fit, double Checks, double Means, double Intervals);

    private Timed TimeLaplace(int seed, bool integrated)
    {
        var start = Stopwatch.GetTimestamp();
        var fit = LaplaceFit.TryFit(_target).RequireFit();
        var fitted = Stopwatch.GetTimestamp();
        LogisticPredictions? rows = null;
        LaplaceCheck[] checks;
        if (_groups)
        {
            checks = [fit.CheckSkew(GroupRates, s_trials.Length), .. fit.CheckTails()];
        }
        else
        {
            rows = new LogisticPredictions(_test, _target.Parameters[0]);
            checks = Warnings(fit, rows);
        }

        var check = Stopwatch.GetTimestamp();
        GC.KeepAlive(checks);
        Prediction prediction;
        long means;
        if (integrated)
        {
            var result = rows!.Integrate(fit);
            prediction = new Prediction();
            result.Means.CopyTo(prediction.Means, 0);
            for (var i = 0; i < rows.Count; i++)
            {
                (prediction.Bounds[2 * i], prediction.Bounds[(2 * i) + 1]) = (result.Lower[i], result.Upper[i]);
            }

            means = Stopwatch.GetTimestamp();
        }
        else
        {
            var draws = fit.Draw(2000, seed + 1000);
            prediction = _groups ? PredictGroups(draws.Positions, new Philox(seed + 2000), out means)
                : Predict(draws.Positions, out means);
        }

        var end = Stopwatch.GetTimestamp();
        double Ms(long stop) => Stopwatch.GetElapsedTime(start, stop).TotalMilliseconds;
        return new Timed(prediction, Ms(fitted), Ms(check), Ms(means), Ms(end));
    }

    private static void Times(string[] cases)
    {
        Header("case", "seed", "nuts_draws_ms", "nuts_means_ms", "nuts_intervals_ms", "fit_ms", "checks_ms",
            "laplace_means_ms", "laplace_intervals_ms", "integrated_ms", "nuts_mean_gap", "nuts_endpoint_gap",
            "laplace_mean_gap", "laplace_endpoint_gap");
        foreach (var name in cases)
        {
            var model = name switch
            {
                "groups" => new Logistic(),
                "large" => new Logistic(4096, 11),
                _ => new Logistic(TestRows, 6, name),
            };
            var trainingRows = name switch
            {
                "groups" => 0,
                "large" => 4096,
                _ => TestRows,
            };
            var reference = new Prediction(model._groups ? s_trials.Length : TestRows);
            var row = 0;
            foreach (var line in File.ReadLines(ReferencePath(name, trainingRows)))
            {
                var fields = Array.ConvertAll(line.Split(','), field => double.Parse(field, CultureInfo.InvariantCulture));
                (reference.Means[row], reference.Bounds[2 * row], reference.Bounds[(2 * row) + 1]) =
                    (fields[0], fields[1], fields[2]);
                row++;
            }

            // Let the JIT finish both methods before the paired runs.
            foreach (var warm in new Action[] { Nuts(2), () => Laplace(2) })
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
                Run nuts;
                (Timed Draws, double Integrated) laplace;
                if (seed % 2 == 0)
                {
                    laplace = Laplace(seed);
                    nuts = model.Measure(false, 4, 500, 500, seed);
                }
                else
                {
                    nuts = model.Measure(false, 4, 500, 500, seed);
                    laplace = Laplace(seed);
                }

                var t = laplace.Draws;
                var integrated = double.IsNaN(laplace.Integrated) ? "" : $"{laplace.Integrated:F4}";
                var nutsScores = model.Scores(nuts.Prediction, reference);
                var scores = model.Scores(t.Prediction, reference);
                Console.WriteLine($"{name},{seed},{nuts.FitMs:F4},{nuts.MeansMs:F4},{nuts.IntervalsMs:F4},{t.Fit:F4}," +
                    $"{t.Checks:F4},{t.Means:F4},{t.Intervals:F4},{integrated},{nutsScores[0]:G6},{nutsScores[2]:G6}," +
                    $"{scores[0]:G6},{scores[2]:G6}");
            }

            Action Nuts(int seed) => () => model.Measure(false, 4, 500, 500, seed);
            (Timed Draws, double Integrated) Laplace(int seed) => (model.TimeLaplace(seed, integrated: false),
                model._groups ? double.NaN : model.TimeLaplace(seed, integrated: true).Intervals);
        }
    }

    // Repeat every fit of the accuracy comparison from zero and four dispersed starts. This needs no reference.
    private static void Starts()
    {
        Header("case", "fits", "failed", "single_evaluations", "dispersed_evaluations");
        var settings = s_priors.SelectMany(prior => s_trialCases.Select(name => (name, prior, TestRows))
            .Append(("large", prior, 4096)))
            .Concat(s_largerCases.Select(name => (name, "base", 4 * TestRows)))
            .Append(("groups", "base", 0));
        foreach (var (name, prior, rows) in settings)
        {
            var failures = 0;
            var single = 0;
            var dispersed = 0;
            int[] seeds = name is "large" or "groups" ? [3] : s_dataSeeds;
            foreach (var seed in seeds)
            {
                var model = name switch
                {
                    "groups" => new Logistic(),
                    "large" => new Logistic(rows, 11, "control", seed, Prior(prior)),
                    _ => new Logistic(rows, 6, name, seed, Prior(prior)),
                };
                var starts = LaplaceOptions.Dispersed(model._columns, extra: 4, scale: 2, seed: 591);
                var attempt = LaplaceFit.TryFit(model._target, new LaplaceOptions { Starts = starts });
                if (attempt.Failure is { } failure)
                {
                    failures++;
                    Console.Error.WriteLine($"{name} {prior} {rows} {seed} {failure}: {attempt.Reason}");
                }

                single += attempt.Searches[0].Evaluations;
                dispersed += attempt.Searches.Sum(search => search.Evaluations);
            }

            Console.WriteLine($"{name} {prior} {rows},{seeds.Length},{failures},{single / (double)seeds.Length:F1}," +
                $"{dispersed / (double)seeds.Length:F1}");
        }
    }

    // One question that needs rows together, and one that a single projection answers.
    private static void Joint()
    {
        Header("case", "question", "nuts", "laplace_draws", "without_draws");
        foreach (var name in new[] { "large", "control", "moderate", "uncommon" })
        {
            var model = name == "large" ? new Logistic(4096, 11) : new Logistic(TestRows, 6, name);
            var fit = LaplaceFit.TryFit(model._target).RequireFit();
            var (sample, _, _) = model.TrialReference();
            var nuts = new double[4 * ReferenceDraws * model._columns];
            sample.CopyDrawsTo(new TensorSpan<double>(nuts, [4, ReferenceDraws, model._columns]));
            var draws = fit.Draw(4 * ReferenceDraws, 1591);
            var rows = new LogisticPredictions(model._test, model._target.Parameters[0]);
            var separate = rows.Integrate(fit);
            var exact = Average(nuts);
            var joint = Average(draws.Positions);
            Print("mean of the average probability", exact.Average(), joint.Average(), separate.Means.Average());
            Print("5% point of the average probability", Quantile(exact, 0.05), Quantile(joint, 0.05), separate.Lower.Average());
            Print("95% point of the average probability", Quantile(exact, 0.95), Quantile(joint, 0.95), separate.Upper.Average());

            // The difference of two rows is itself a linear combination of the coefficients.
            var gap = new double[model._columns];
            TensorPrimitives.Subtract(rows.Row(0), rows.Row(1), gap);
            var (center, sd) = fit.Project(gap);
            Print("chance that row 0 beats row 1", Share(nuts), Share(draws.Positions),
                NormalDistribution.Standard.CumulativeProbability(center / sd));

            void Print(string question, double reference, double laplace, double without) =>
                Console.WriteLine($"{name},{question},{reference:F5},{laplace:F5},{without:F5}");

            double Share(ReadOnlySpan<double> positions)
            {
                var count = 0;
                for (var i = 0; i < positions.Length; i += model._columns)
                {
                    count += Dot(gap, positions.Slice(i, model._columns)) > 0 ? 1 : 0;
                }

                return count / (double)(positions.Length / model._columns);
            }

            double[] Average(ReadOnlySpan<double> positions)
            {
                var result = new double[positions.Length / model._columns];
                var probabilities = new double[rows.Count];
                for (var i = 0; i < result.Length; i++)
                {
                    rows.Evaluate(positions.Slice(i * model._columns, model._columns), probabilities);
                    result[i] = TensorPrimitives.Sum<double>(probabilities) / probabilities.Length;
                }

                Array.Sort(result);
                return result;
            }
        }
    }

    // A model with a known posterior for one quantity, such as a probability or the diagonal of a mixture. Below gives the
    // exact mass below a probability, and Quantile is its inverse.
    private sealed record ExactCase(string Family, string Setting, int Dimensions, CompiledModel Model, double Mean,
        Func<double, double> Below, Func<double, double> Quantile)
    {
        internal double[] Axis { get; } = [.. Enumerable.Repeat(1 / Math.Sqrt(Dimensions), Dimensions)];

        // The gaps in the mean and the interval, then in each tail. The last three take the worse of the two sides.
        internal double[] Gaps(double mean, Func<double, double> quantile) =>
            [Math.Abs(mean - Mean), Math.Max(Math.Abs(quantile(0.05) - Quantile(0.05)), Math.Abs(quantile(0.95) - Quantile(0.95))),
                .. s_tails.Select(t => Math.Max(Math.Abs(Below(quantile(t)) - t), Math.Abs(1 - Below(quantile(1 - t)) - t)))];
    }

    private static ExactCase ExactProbability(string family, string setting, double a, double b)
    {
        var model = new Model();
        model.Parameter("p", new Beta(a, b));
        var exact = new BetaDistribution(a, b);
        return new ExactCase(family, setting, 1, model.Compile(), a / (a + b), exact.CumulativeProbability, exact.Quantile);
    }

    private static IEnumerable<ExactCase> ExactModels()
    {
        foreach (var a in new[] { 0.5, 1, 2, 4, 8, 16, 32, 64, 128, 256 })
        {
            yield return ExactProbability("symmetric", $"{a}", a, a);
        }

        foreach (var (k, n) in new[] { (0, 9), (1, 9), (3, 9), (6, 9), (1, 50), (5, 50), (20, 50), (60, 90), (5, 500), (50, 500),
            (200, 500), (30, 2000), (600, 2000) })
        {
            yield return ExactProbability("skewed", $"{k}/{n}", k + 1, n - k + 1);
        }

        yield return Mix("normal", "standard", 1, (1, 0, 1));
        foreach (var distance in new[] { 4, 6, 8, 12, 16, 20 })
        {
            foreach (var weight in new[] { 0.001, 0.1 })
            {
                foreach (var d in new[] { 1, 6 })
                {
                    yield return Mix("diagonal", $"{distance}/{weight}", d, (1 - weight, 0, 1), (weight / 2, -distance, 1),
                        (weight / 2, distance, 1));
                }
            }

            yield return Mix("one side", $"{distance}/0.1", 1, (0.9, 0, 1), (0.1, distance, 1));
        }

        foreach (var distance in new[] { 3, 5, 6, 8, 10 })
        {
            yield return Mix("narrow", $"{distance}/0.1", 1, (0.9, 0, 1), (0.05, -distance, 0.1), (0.05, distance, 0.1));
        }

        static ExactCase Mix(string family, string setting, int d, params (double Weight, double Mean, double Sd)[] parts)
        {
            // Integrate the logistic of the diagonal coordinate over each component.
            var mean = parts.Sum(c => c.Weight * LogisticPredictions.Mean(c.Mean, c.Sd));
            double Below(double p) => parts.Sum(c =>
                c.Weight * NormalDistribution.Standard.CumulativeProbability((Math.Log(p / (1 - p)) - c.Mean) / c.Sd));
            double Point(double probability)
            {
                double low = -60;
                double high = 60;
                for (var i = 0; i < 200; i++)
                {
                    var middle = (low + high) / 2;
                    (low, high) = parts.Sum(c => c.Weight * NormalDistribution.Standard.CumulativeProbability(
                        (middle - c.Mean) / c.Sd)) < probability ? (middle, high) : (low, middle);
                }

                return Sigmoid(low);
            }

            return new ExactCase(family, setting, d, AnalyticCases.Mixture(d, parts), mean, Below, Point);
        }
    }

    // Only the last columns use the exact answers.
    private static void ExactCases()
    {
        Header("family", "setting", "dimensions", "failure", "skew", "width", "slope_rise", "skew_warning",
            "tail_axes_warning", "tail_warning", "mean_gap", "endpoint_gap", "tail_gap_5", "tail_gap_1",
            "mean_wrong", "endpoint_wrong", "tail_wrong");
        foreach (var exact in ExactModels())
        {
            var key = $"{exact.Family},{exact.Setting},{exact.Dimensions}";
            var attempt = LaplaceFit.TryFit(exact.Model);
            if (attempt.Fit is not { } fit)
            {
                Console.WriteLine($"{key},{attempt.Failure},,,,,,,,,,,,,");
                continue;
            }

            void Predict(ReadOnlySpan<double> point, Span<double> result) => result[0] = Sigmoid(Dot(exact.Axis, point));
            var skew = fit.CheckSkew(Predict, 1);
            var axes = fit.CheckTails();
            var tails = fit.CheckTails(new LinearDirection("diagonal", exact.Axis));
            var (center, sd) = fit.Project(exact.Axis);
            var gaps = exact.Gaps(LogisticPredictions.Mean(center, sd),
                p => Sigmoid(center + (sd * NormalDistribution.Standard.Quantile(p))));
            Console.WriteLine($"{key},,{skew.Value:G6},{tails[0].Value:G6},{tails[1].Value:G6}," +
                $"{Bit(skew.Warns)},{Bit(axes.Any(c => c.Warns))},{Bit(tails.Any(c => c.Warns))},{gaps[0]:G6},{gaps[1]:G6}," +
                $"{gaps[2]:G6},{gaps[3]:G6},{Bit(gaps[0] >= MeanLimit)},{Bit(gaps[1] >= EndpointLimit)},{Bit(TailWrong(gaps[2..]))}");
        }
    }

    private static int Bit(bool value) => value ? 1 : 0;

    private static bool TailWrong(double[] gaps) => gaps[0] >= TailFraction * s_tails[0] || gaps[1] >= TailFraction * s_tails[1];

    // Count caught failures, missed failures and false alarms from the archived files.
    private static void AuditTrial()
    {
        static string[][] Read(string file) => [.. File.ReadLines(Path.Combine("docs", "bayesian-laplace", file)).Skip(1)
            .Select(line => line.Split(','))];
        static double Value(string field) => double.Parse(field, CultureInfo.InvariantCulture);

        var exact = Read("trial-exact.csv").Where(r => r[3].Length == 0).ToArray();
        foreach (var group in exact.GroupBy(r => r[0]))
        {
            Rules($"Exact, {group.Key}", group.Select(r => new Outcome(r[7] == "1", r[9] == "1", r[14] == "1", r[15] == "1",
                r[16] == "1")));
        }

        Rules("Exact, all", exact.Select(r => new Outcome(r[7] == "1", r[9] == "1", r[14] == "1", r[15] == "1", r[16] == "1")));

        var scores = Read("trial-scores.csv");
        Console.WriteLine($"Fits {scores.Select(r => (r[0], r[1], r[2], r[3])).Distinct().Count()}, " +
            $"failed {scores.Count(r => r[6].Length > 0)}, prediction sets {scores.Count(r => r[6].Length == 0)}");
        var regressions = scores.Where(r => r[6].Length == 0 && r[0] != "groups").ToArray();
        Rules("Regressions, all", regressions.Select(Label));

        // The two tail limits separately, and what the predictions without a warning were like.
        static bool Warned(string[] r) => r[16] == "1" || r[17] == "1";
        var wrong = regressions.Where(r => Value(r[10]) >= TailFraction * s_tails[0]).ToArray();
        Console.WriteLine($"5% tail alone: wrong {wrong.Length}, right {regressions.Length - wrong.Length}; either check " +
            $"caught {wrong.Count(Warned)}, false alarms {regressions.Except(wrong).Count(Warned)}. " +
            $"1% tail alone: right {regressions.Count(r => Value(r[11]) < TailFraction * s_tails[1])}, " +
            $"between 0.2 and 0.3 points {regressions.Count(r => Value(r[11]) is >= 0.002 and < 0.003)}");
        var quiet = regressions.Where(r => !Warned(r)).ToArray();
        Console.WriteLine($"No warning: {quiet.Length}, met mean and endpoint limits " +
            $"{quiet.Count(r => !Label(r).Mean && !Label(r).Endpoint)}; largest gaps in points: mean " +
            $"{100 * quiet.Max(r => Value(r[7])):F3}, one prediction {100 * quiet.Max(r => Value(r[8])):F3}, endpoint " +
            $"{100 * quiet.Max(r => Value(r[9])):F3}, 5% tail {100 * quiet.Max(r => Value(r[10])):F2}, " +
            $"1% tail {100 * quiet.Max(r => Value(r[11])):F2}");
        Console.WriteLine($"Mean gap within 0.02 points of its limit: " +
            $"{regressions.Count(r => Math.Abs(Value(r[7]) - MeanLimit) < 0.0002)}");
        foreach (var group in regressions.GroupBy(r => r[5]))
        {
            Rules($"Regressions, population {group.Key}", group.Select(Label));
        }

        foreach (var group in regressions.GroupBy(r => r[1]))
        {
            Rules($"Regressions, prior {group.Key}", group.Select(Label));
        }

        foreach (var group in regressions.GroupBy(r => (r[0], r[1], r[2], r[5])))
        {
            var labels = group.Select(Label).ToArray();
            Console.WriteLine($"Setting {string.Join(' ', group.Key.Item1, group.Key.Item2, group.Key.Item3, group.Key.Item4)}: " +
                $"n {labels.Length}, mean gap {100 * group.Min(r => Value(r[7])):F3}-{100 * group.Max(r => Value(r[7])):F3}, " +
                $"endpoint {100 * group.Min(r => Value(r[9])):F3}-{100 * group.Max(r => Value(r[9])):F3}, " +
                $"tail 5% {100 * group.Max(r => Value(r[10])):F2}, tail 1% {100 * group.Max(r => Value(r[11])):F2}, " +
                $"pass all {labels.Count(l => !l.AnyWrong)}, pass mean and endpoint {labels.Count(l => !l.Mean && !l.Endpoint)}, " +
                $"skew {labels.Count(l => l.SkewWarns)}, tails {labels.Count(l => l.TailWarns)}");
        }

        // Medians over both processes. A speedup is the median of the paired ratios.
        foreach (var group in Read("trial-times.csv").GroupBy(r => r[1]))
        {
            var runs = group.ToArray();
            string Middle(params int[] columns) => string.Join(' ', columns.Select(c =>
                Stats.Median<double>(runs.Select(r => Value(r[c])).ToArray()).ToString("F2", CultureInfo.InvariantCulture)));
            string Ratio(int nuts, int laplace)
            {
                var ratios = runs.Select(r => Value(r[nuts]) / Value(r[laplace])).ToArray();
                return $"{Stats.Median<double>(ratios):F1} (lowest {ratios.Min():F1})";
            }

            Console.WriteLine($"Times {group.Key}: NUTS {Middle(3, 4, 5)}, Laplace {Middle(6, 7, 8, 9)}; speedup " +
                $"means {Ratio(4, 8)}, intervals {Ratio(5, 9)}" +
                (runs[0][10].Length == 0 ? "" : $", integrated {Middle(10)}, speedup {Ratio(5, 10)}"));
        }

        static Outcome Label(string[] r) => new(r[16] == "1", r[17] == "1", Value(r[7]) >= MeanLimit,
            Value(r[9]) >= EndpointLimit, TailWrong([Value(r[10]), Value(r[11])]));

        static void Rules(string name, IEnumerable<Outcome> outcomes)
        {
            var rows = outcomes.ToArray();
            Print("mean", r => r.Mean);
            Print("endpoint", r => r.Endpoint);
            Print("mean or endpoint", r => r.Mean || r.Endpoint);
            Print("tail", r => r.Tail);
            Print("any", r => r.AnyWrong);

            void Print(string kind, Func<Outcome, bool> wrong)
            {
                var bad = rows.Count(wrong);
                string Count(Func<Outcome, bool> warns) => $"{rows.Count(r => wrong(r) && warns(r))}/" +
                    $"{rows.Count(r => !wrong(r) && warns(r))}";
                Console.WriteLine($"{name}; {kind}: wrong {bad}, right {rows.Length - bad}; caught/false alarms " +
                    $"skew {Count(r => r.SkewWarns)}, tails {Count(r => r.TailWarns)}, " +
                    $"either {Count(r => r.SkewWarns || r.TailWarns)}");
            }
        }
    }

    private readonly record struct Outcome(bool SkewWarns, bool TailWarns, bool Mean, bool Endpoint, bool Tail)
    {
        internal bool AnyWrong => Mean || Endpoint || Tail;
    }
}
