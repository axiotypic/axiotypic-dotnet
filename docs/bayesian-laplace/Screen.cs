// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace LogisticComparison;

internal sealed partial class Logistic
{
    private const double MeanLimit = 0.002;

    // Score the archived CSVs separately so screen can run without access to any labels.
    internal static void AuditScreens()
    {
        static IEnumerable<string[]> Read(string file) =>
            File.ReadLines(Path.Combine("docs", "bayesian-laplace", file)).Skip(1).Select(line => line.Split(','));

        static double Value(string field) => double.Parse(field, CultureInfo.InvariantCulture);
        static bool Failed(string mean, string bounds) => Value(mean) >= MeanLimit || Value(bounds) >= 0.01;

        var probes = Read("screen.csv").ToDictionary(r => (r[0], r[1]));
        var limits = Read("stress-scores.csv").Where(r => r[4] == "limit")
            .ToDictionary(r => (r[0], r[1]), r => Failed(r[6], r[8]));
        var large = Read("scores.csv").Single(r => r[0] == "4096" && r[1] == "Integrated Gaussian");
        limits.Add(("large", "3"), Failed(large[4], large[6]));
        if (limits.Count != probes.Count)
        {
            throw new InvalidOperationException("Unmatched screen and reference cases.");
        }

        Count("Reciprocal condition", r => Value(r[2]) < 0.01);
        Count("Weight fraction", r => Value(r[5]) < 0.9);
        Count("Reweighted predictions", r => Value(r[7]) >= MeanLimit);
        Count("Shift", r => Value(r[3]) >= MeanLimit);
        Count("Shift at 80%", r => Value(r[3]) >= 0.8 * MeanLimit);
        var fresh = Read("quadrature.csv").Where(r => Value(r[1]) >= 15);
        Print("New data, means only", fresh.Select(r => (Value(r[4]) >= MeanLimit, Value(r[2]) >= MeanLimit)));

        var models = Read("tail-models.csv").ToDictionary(r => (r[0], r[1]));
        var intervals = Read("stress-scores.csv").Where(r => r[4] == "limit")
            .ToDictionary(r => (r[0], r[1]), r => Value(r[8]) >= 0.01);
        intervals.Add(("large", "3"), Value(large[6]) >= 0.01);
        Print("Endpoints, either side", intervals.Select(p => (p.Value, models[p.Key][6] == "1")));
        Print("Endpoints, paired", intervals.Select(p => (p.Value, models[p.Key][8] == "1")));
        Count("Shift or paired", r => Value(r[3]) >= MeanLimit || models[(r[0], r[1])][8] == "1");

        var tails = Read("tails.csv").ToArray();
        Summarize("Single peak", tails.Where(r => r[0] is not ("two" or "satellites" or "challenge")));
        Summarize("Separated", tails.Where(r => r[0] is "two" or "satellites"));
        Summarize("Extra challenges", tails.Where(r => r[0] == "challenge"));

        static void Summarize(string group, IEnumerable<string[]> examples)
        {
            var rows = examples.ToArray();
            Print($"{group}, paired axes", rows.Select(r => (r[13] == "1", r[14] == "1")));
            Print($"{group}, paired with projection", rows.Select(r => (r[13] == "1", r[15] == "1")));
            Print($"{group}, extended with projection", rows.Select(r => (r[13] == "1", r[17] == "1")));
        }

        void Count(string name, Func<string[], bool> warn) =>
            Print(name, limits.Select(pair => (pair.Value, warn(probes[pair.Key]))));

        static void Print(string name, IEnumerable<(bool Bad, bool Warn)> rows)
        {
            var data = rows.ToArray();
            Console.WriteLine($"{name}  flagged {data.Count(r => r.Bad && r.Warn)} of {data.Count(r => r.Bad)}," +
                $" false alarms {data.Count(r => !r.Bad && r.Warn)} of {data.Count(r => !r.Bad)}");
        }
    }

    // No reference draws, test outcomes or benchmark scores enter these checks.
    internal static void Screen()
    {
        var warm = new Logistic(TestRows, 6);
        var start = Stopwatch.GetTimestamp();
        do
        {
            warm.Probe("control", "3", report: false);
        }
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < 1.5);

        Console.WriteLine(string.Join(',', "case", "data_seed", "rcond", "shift_gap", "half_step_change",
            "ess_fraction", "ess_warnings", "reweighted_gap", "reweighted_warnings", "shift_ms",
            "weights_ms", "reweighted_ms", "shift_warning"));
        foreach (var (model, name, seed) in Benchmarks())
        {
            model.Probe(name, seed, report: true);
        }
    }

    private static IEnumerable<(Logistic Model, string Name, string Seed)> Benchmarks()
    {
        yield return (new Logistic(4096, 11), "large", "3");
        yield return (new Logistic(), "groups", "");
        foreach (var name in s_mainCases.Skip(1).Concat(s_sweepCases))
        {
            foreach (var seed in s_dataSeeds)
            {
                yield return (new Logistic(TestRows, 6, name, seed), name, $"{seed}");
            }
        }
    }

    private void Probe(string name, string dataSeed, bool report)
    {
        var (fit, factor) = FitGaussian(verify: false);
        var mode = fit.Point.ToArray();
        var rcond = factor.EstimateReciprocalConditionNumber();
        var check = ShiftGap(mode, factor, 0.05);
        var shift = 0.0;
        const int Repeats = 8;
        var shiftTimes = new double[Repeats];
        var weightTimes = new double[Repeats];
        var predictionTimes = new double[Repeats];
        var fractions = new double[Repeats];
        var gaps = new double[Repeats];
        for (var i = 0; i < Repeats; i++)
        {
            var start = Stopwatch.GetTimestamp();
            shift = ShiftGap(mode, factor, 0.1);
            var middle = Stopwatch.GetTimestamp();
            (fractions[i], gaps[i], var weighted) = Reweight(mode, factor, 3003 + i);
            var end = Stopwatch.GetTimestamp();
            shiftTimes[i] = Stopwatch.GetElapsedTime(start, middle).TotalMilliseconds;
            weightTimes[i] = Stopwatch.GetElapsedTime(middle, weighted).TotalMilliseconds;
            predictionTimes[i] = Stopwatch.GetElapsedTime(middle, end).TotalMilliseconds;
        }

        if (!double.IsFinite(shift) || !double.IsFinite(check) || !fractions.All(double.IsFinite)
            || !gaps.All(double.IsFinite))
        {
            throw new InvalidOperationException("Nonfinite diagnostic.");
        }

        if (report)
        {
            Console.WriteLine($"{name},{dataSeed},{rcond:G9},{shift:G9},{Math.Abs(shift - check):G9}," +
                $"{Median(fractions):G9},{fractions.Count(x => x < 0.9)}," +
                $"{Median(gaps):G9},{gaps.Count(x => x >= MeanLimit)}," +
                $"{Median(shiftTimes):F5},{Median(weightTimes):F5},{Median(predictionTimes):F5}," +
                $"{(shift >= MeanLimit ? 1 : 0)}");
        }

        static double Median(double[] x) => Stats.Median<double>(x);
    }

    // Contract the third derivative of the log target with the covariance using
    // centered differences of gradients along the columns of L^(-T), where H = LL^T.
    private double ShiftGap(double[] mode, CholeskyFactorization factor, double step)
    {
        var workspace = new double[_target.WorkspaceLength];
        var center = new double[_columns];
        _target.Evaluate(mode, center, workspace);
        var sum = new double[_columns];
        var direction = new double[_columns];
        var point = new double[_columns];
        var gradient = new double[_columns];
        for (var j = 0; j < _columns; j++)
        {
            Array.Clear(direction);
            direction[j] = step;
            factor.SolveLower(direction, direction, transpose: true);
            for (var sign = -1; sign <= 1; sign += 2)
            {
                for (var i = 0; i < _columns; i++)
                {
                    point[i] = mode[i] + sign * direction[i];
                }

                _target.Evaluate(point, gradient, workspace);
                for (var i = 0; i < _columns; i++)
                {
                    sum[i] += (gradient[i] - center[i]) / (2 * step * step);
                }
            }
        }

        var shift = factor.Solve(sum);
        var total = 0.0;
        var rows = _groups ? s_trials.Length : TestRows;
        for (var i = 0; i < rows; i++)
        {
            var p = Rate(mode, i);
            var change = _groups
                ? shift[0] + Math.Exp(mode[1]) * (mode[i + 2] * shift[1] + shift[i + 2])
                : Dot(_test.AsSpan(i * _columns, _columns), shift);
            total += p * (1 - p) * Math.Abs(change);
        }

        return total / rows;
    }

    private double Rate(ReadOnlySpan<double> point, int row) => _groups
        ? Sigmoid(point[0] + Math.Exp(point[1]) * point[row + 2])
        : Sigmoid(Dot(_test.AsSpan(row * _columns, _columns), point));

    // Compare weighted and unweighted means on exactly the same Gaussian draws.
    private (double Fraction, double Gap, long Weighted) Reweight(double[] mode, CholeskyFactorization factor, int seed)
    {
        const int Count = 256;
        var draws = new double[Count * _columns];
        NormalDistribution.Standard.Sample(draws, new Philox(seed));
        var weights = new double[Count];
        var workspace = new double[_target.WorkspaceLength];
        var gradient = new double[_columns];
        for (var i = 0; i < Count; i++)
        {
            var point = draws.AsSpan(i * _columns, _columns);
            var radius = Dot(point, point);
            factor.SolveLower(point, point, transpose: true);
            for (var j = 0; j < _columns; j++)
            {
                point[j] += mode[j];
            }

            weights[i] = _target.Evaluate(point, gradient, workspace) + 0.5 * radius;
        }

        var max = weights.Max();
        var sum = 0.0;
        for (var i = 0; i < Count; i++)
        {
            weights[i] = Math.Exp(weights[i] - max);
            sum += weights[i];
        }

        var fraction = sum * sum / (Count * Dot(weights, weights));
        var weighted = Stopwatch.GetTimestamp();
        var total = 0.0;
        var rows = _groups ? s_trials.Length : TestRows;
        for (var row = 0; row < rows; row++)
        {
            var change = 0.0;
            for (var i = 0; i < Count; i++)
            {
                var p = Rate(draws.AsSpan(i * _columns, _columns), row);
                change += (weights[i] / sum - 1.0 / Count) * p;
            }

            total += Math.Abs(change);
        }

        return (fraction, total / rows, weighted);
    }
}
