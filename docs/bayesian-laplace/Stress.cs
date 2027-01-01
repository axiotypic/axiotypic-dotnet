// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace LogisticComparison;

internal sealed partial class Logistic
{
    private static readonly int[] s_trials = [12, 45, 8, 110, 30, 22, 64, 5];
    private static readonly int[] s_successes = [3, 21, 1, 62, 9, 14, 25, 4];
    private static readonly string[] s_mainCases =
        ["groups", "uncommon", "rare", "overlap", "near", "correlated", "control"];
    private static readonly string[] s_sweepCases = ["balanced", "moderate", "lower", "split64", "split32"];
    private static readonly int[] s_dataSeeds = [3, 11, 12, 13, 14];
    private readonly bool _groups;
    private readonly int _hits;

    private static double Coefficient(int j, string scenario) => j switch
    {
        0 when scenario == "balanced" => 0,
        0 when scenario == "moderate" => -1,
        0 when scenario == "lower" => -2,
        0 when scenario == "uncommon" => -3,
        0 when scenario == "rare" => -5,
        _ => j % 2 == 0 ? 0.3 : -0.3,
    };

    private static int? ExceptionsPerSide(string name) => name switch
    {
        "split64" => 64,
        "split32" => 32,
        "overlap" => 8,
        "near" => 1,
        _ => null,
    };

    // The first predictor divides the rows in half. For each exception, copy its predictor
    // values to a row with the opposite response so no linear classifier can separate the data.
    private static void Separate(double[] design, double[] hits, int columns, int flips, bool training, Philox random)
    {
        for (var i = 0; i < hits.Length; i++)
        {
            var positive = i % 2 == 0;
            design[i * columns + 1] = positive ? 1 : -1;
            var exception = training ? i < 2 * flips : random.NextDouble() < 2.0 * flips / hits.Length;
            hits[i] = positive == exception ? 0 : 1;
            if (training && i < 2 * flips)
            {
                Array.Copy(design, i * columns, design, (i + 2 * flips) * columns, columns);
            }
        }
    }

    // Same noncentered model as Workload.Hierarchy. The spread coordinate is its logarithm.
    private Logistic()
    {
        _groups = true;
        _training = [];
        _test = [];
        _observed = [];
        _hits = s_successes.Sum();
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 1.5));
        var spread = model.Parameter("spread", new HalfNormal(1));
        var z = model.Parameter("deviation", new Normal(0, 1), new Dimension("group", s_trials.Length));
        var rate = model.Deterministic("rate", Functions.Logistic(average + spread * z));
        model.Observe("successes", new Binomial(rate), Response.Binomial(s_successes, s_trials));
        _target = model.Compile();
        _columns = _target.CoordinateCount;
    }

    // Differentiate the binomial log likelihood and the transformed half-normal prior by hand.
    private double CheckGroups(double[] mode, double[] precision)
    {
        var d = _columns;
        var spread = Math.Exp(mode[1]);
        var exact = new double[d * d];
        exact[0] = 1 / 2.25;
        exact[d + 1] = 2 * spread * spread;
        for (var g = 0; g < s_trials.Length; g++)
        {
            var index = g + 2;
            var offset = spread * mode[index];
            var p = Sigmoid(mode[0] + offset);
            var residual = s_successes[g] - s_trials[g] * p;
            var gradient = new double[d];
            gradient[0] = 1;
            gradient[1] = offset;
            gradient[index] = spread;
            exact[index * d + index] = 1;
            exact[d + 1] -= residual * offset;
            exact[d + index] -= residual * spread;
            exact[index * d + 1] -= residual * spread;
            for (var i = 0; i < d; i++)
            {
                for (var j = 0; j < d; j++)
                {
                    exact[i * d + j] += s_trials[g] * p * (1 - p) * gradient[i] * gradient[j];
                }
            }
        }

        var error = exact.Zip(precision, (a, b) => Math.Abs(a - b)).Max();
        return error < 1e-6 ? error : throw new InvalidOperationException("Incorrect group curvature.");
    }

    private Prediction PredictGroups(ReadOnlySpan<double> draws, Philox random, out long means, bool newGroup = true)
    {
        var count = draws.Length / _columns;
        var rows = s_trials.Length + (newGroup ? 1 : 0);
        var result = new Prediction(rows);
        var values = new double[rows * count];
        var tail = 0;
        for (var i = 0; i < count; i++)
        {
            var draw = draws.Slice(i * _columns, _columns);
            var spread = Math.Exp(draw[1]);
            for (var g = 0; g < rows; g++)
            {
                var z = g == s_trials.Length ? NormalDistribution.Standard.Sample(random) : draw[g + 2];
                var p = Sigmoid(draw[0] + spread * z);
                result.Means[g] += p;
                values[g * count + i] = p;
            }

            if (newGroup && values[s_trials.Length * count + i] < 0.2)
            {
                tail++;
            }
        }

        for (var g = 0; g < rows; g++)
        {
            result.Means[g] /= count;
        }

        result.NewGroupTail = (double)tail / count;
        means = Stopwatch.GetTimestamp();
        Intervals(result, values, count);
        return result;
    }

    internal static void Stress(string[] cases)
    {
        if (cases is ["replicate" or "sweep"])
        {
            var sweep = cases[0] == "sweep";
            var extra = sweep ? s_sweepCases : s_mainCases[1..];
            var seeds = sweep ? s_dataSeeds : s_dataSeeds[1..];
            foreach (var seed in seeds)
            {
                foreach (var scenario in extra)
                {
                    new Logistic(TestRows, 6, scenario, seed).CompareStress(scenario, seed, measure: false);
                }
            }

            return;
        }

        foreach (var name in cases.Length == 0 ? s_mainCases : cases)
        {
            if (!s_mainCases.Contains(name))
            {
                throw new ArgumentException("Unknown comparison.", nameof(cases));
            }

            var model = name == "groups" ? new Logistic() : new Logistic(TestRows, 6, name);
            model.CompareStress(name, 3, measure: true);
        }
    }

    private void CompareStress(string name, int trainingSeed, bool measure)
    {
        const int ReferenceSeed = 20261227;
        var test = _groups ? "" : $", test successes {_observed.Sum()}";
        Console.WriteLine($"Case {name}, seed {trainingSeed}, training successes {_hits}{test}");
        var focus = Focus(name);
        Prediction gaussian;
        if (_groups)
        {
            FitGaussian(verify: true);
            var draws = new double[262144 * _columns];
            DrawGaussian(draws, 20261228);
            gaussian = PredictGroups(draws, new Philox(20263228), out _);
            Spread("Laplace", draws);
        }
        else
        {
            gaussian = Integrated(verify: true);
        }

        var reference = Measure(false, 4, 1000, 8000, ReferenceSeed);
        var target = reference.Prediction;
        var diagnostics = Report.Diagnostics(reference.Sample!);
        Print("reference", ReferenceSeed, target, null, diagnostics);
        if (diagnostics[1] != 0 || diagnostics[2] != 0 || !(diagnostics[4] < 1.01)
            || !(diagnostics[5] >= 400 && diagnostics[6] >= 400 && diagnostics[7] > 0.3))
        {
            throw new InvalidOperationException($"Check the NUTS reference for {name}.");
        }

        Print("limit", _groups ? 20261228 : 0, gaussian, null, []);
        if (!measure)
        {
            return;
        }

        var positions = new double[32000 * _columns];
        reference.Sample!.CopyDrawsTo(new TensorSpan<double>(positions, [4, 8000, _columns]));
        var random = new Philox(ReferenceSeed + 2000);
        var half = positions.Length / 2;
        var left = Project(positions.AsSpan(0, half));
        var right = Project(positions.AsSpan(half));
        Print("halves", ReferenceSeed, left, null, [], right);

        if (_groups)
        {
            CheckRates(reference.Sample!, target);
            Spread("NUTS", positions);
            for (var g = 0; g < target.Means.Length; g++)
            {
                Console.WriteLine($"Group {g + 1} {Values(target, g)} {Values(gaussian, g)}");
            }
        }

        foreach (var (seed, laplace, run) in TimedPairs(4, 500))
        {
            Print(laplace ? "Laplace" : "NUTS", seed, run.Prediction, run,
                run.Sample is null ? [] : Report.Diagnostics(run.Sample));
        }

        Prediction Project(ReadOnlySpan<double> draws) =>
            _groups ? PredictGroups(draws, random, out _) : Predict(draws, out _);

        static string Values(Prediction p, int g) =>
            Report.Values([p.Means[g], p.Bounds[2 * g], p.Bounds[2 * g + 1]]);

        void Print(string method, int seed, Prediction p, Run? run, double[] stats, Prediction? comparison = null)
        {
            var scores = Scores(p, comparison ?? target);
            if (!scores.All(double.IsFinite) || !stats.All(double.IsFinite))
            {
                throw new InvalidOperationException("Nonfinite benchmark result.");
            }

            var timing = run is null ? ",," : $"{run.FitMs:F4},{run.MeansMs:F4},{run.IntervalsMs:F4}";
            var detail = _groups
                ? $",,{p.Means[^1]:G9},{p.Bounds[^2]:G9},{p.Bounds[^1]:G9},{p.NewGroupTail:G9}"
                : $"{scores[3]:G9},{scores[4]:G9},{focus.Average(i => p.Means[i]):G9},,,";
            var checks = stats.Length == 0 ? ",,,,,,," : string.Join(',',
                stats.Select(x => x.ToString("G9", CultureInfo.InvariantCulture)));
            Console.WriteLine($"Data {name},{trainingSeed},{_hits},{method},{seed},{timing}," +
                $"{scores[0]:G9},{scores[1]:G9},{scores[2]:G9},{detail},{checks}");
        }
    }

    private void Spread(string method, double[] positions)
    {
        var values = new double[positions.Length / _columns];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = Math.Exp(positions[i * _columns + 1]);
        }

        Array.Sort(values);
        Console.WriteLine($"Spread {method} {Quantile(values, 0.5):G9} " +
            $"{Quantile(values, 0.05):G9} {Quantile(values, 0.95):G9}");
    }

    private static void CheckRates(NutsSample sample, Prediction target)
    {
        var rates = sample.ToPosterior()["rate"];
        for (var g = 0; g < s_trials.Length; g++)
        {
            if (Math.Abs(rates.Draws(g).Average() - target.Means[g]) > 1e-12)
            {
                throw new InvalidOperationException("The group prediction differs from the compiled graph.");
            }
        }
    }

    private int[] Focus(string name)
    {
        if (_groups)
        {
            return [];
        }

        var rows = Enumerable.Range(0, TestRows);
        if (ExceptionsPerSide(name).HasValue)
        {
            return rows.Where(i => _test[i * _columns + 1] == -1).ToArray();
        }

        // Select the highest true risks before fitting either method.
        var beta = Enumerable.Range(0, _columns).Select(j => Coefficient(j, name)).ToArray();
        return rows.OrderByDescending(i => Dot(_test.AsSpan(i * _columns, _columns), beta)).Take(52).ToArray();
    }
}
