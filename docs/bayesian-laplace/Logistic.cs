// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;

namespace LogisticComparison;

// Benchmark only. The prediction and precision checks depend on the specific model.
internal sealed partial class Logistic
{
    private const int TestRows = 512;
    private readonly int _columns;
    private readonly CompiledModel _target;
    private readonly double[] _training;
    private readonly double[] _test;
    private readonly double[] _observed;

    internal Logistic(int rows, int columns, string scenario = "control", int trainingSeed = 3,
        RealDistribution? prior = null)
    {
        _columns = columns;
        (_training, var hits) = Data(rows, columns, trainingSeed, scenario, training: true);
        (_test, _observed) = Data(TestRows, columns, 20261223 + trainingSeed, scenario, training: false);
        _hits = (int)hits.Sum();
        var model = new Model();
        var beta = model.Parameter("beta", prior ?? new Normal(0, 2), new Dimension("coefficient", columns));
        var predictor = Functions.Dot(new ReadOnlyTensorSpan<double>(_training, [rows, columns]), beta);
        var y = Expr.Constant(hits);
        model.AddLogDensity(Functions.Sum((y * Functions.LogLogistic(predictor))
            + ((1 - y) * Functions.Log1mLogistic(predictor))));
        _target = model.Compile();
    }

    private static (double[], double[]) Data(int rows, int columns, int seed, string scenario, bool training)
    {
        var random = new Philox(seed);
        var design = new double[rows * columns];
        var hits = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            var eta = 0.0;
            for (var j = 0; j < columns; j++)
            {
                var x = j == 0 ? 1 : NormalDistribution.Standard.Sample(random);
                if (scenario == "correlated" && j == 2)
                {
                    const double Rho = 0.99;
                    x = Rho * design[i * columns + 1] + Math.Sqrt(1 - Rho * Rho) * x;
                }

                design[i * columns + j] = x;
                eta += x * Coefficient(j, scenario);
            }

            hits[i] = random.NextDouble() < Sigmoid(eta) ? 1 : 0;
        }

        if (ExceptionsPerSide(scenario) is int flips)
        {
            Separate(design, hits, columns, flips, training, random);
        }

        return (design, hits);
    }

    private static double Sigmoid(double value) => 1 / (1 + Math.Exp(-value));

    private static double Dot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var result = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            result += x[i] * y[i];
        }

        return result;
    }

    private (LbfgsResult Mode, CholeskyFactorization Factor) FitGaussian(bool verify)
    {
        var d = _columns;
        var workspace = new double[_target.WorkspaceLength];
        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var log = _target.Evaluate(point, gradient, workspace);
            foreach (ref var value in gradient)
            {
                value = -value;
            }

            return -log;
        }

        var options = new LbfgsOptions { GradientTolerance = 1e-6 };
        var fit = Lbfgs.Minimize(Loss, new double[d], options);
        if (!fit.Converged)
        {
            throw new InvalidOperationException($"L-BFGS stopped with {fit.Status}, gradient norm {fit.GradientNorm}.");
        }

        const double Step = 1e-5;
        var precision = new double[d * d];
        var point = fit.Point.ToArray();
        var high = new double[d];
        var low = new double[d];
        for (var j = 0; j < d; j++)
        {
            var center = point[j];
            point[j] = center + Step;
            Loss(point, high);
            point[j] = center - Step;
            Loss(point, low);
            point[j] = center;
            for (var i = 0; i < d; i++)
            {
                precision[i * d + j] = (high[i] - low[i]) / (2 * Step);
            }
        }

        for (var i = 0; i < d; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var a = precision[i * d + j];
                var b = precision[j * d + i];
                if (Math.Abs(a - b) > 1e-6)
                {
                    throw new InvalidOperationException("Asymmetric precision.");
                }

                precision[i * d + j] = precision[j * d + i] = (a + b) / 2;
            }
        }

        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(precision, [d, d]));
        var reciprocal = factor.EstimateReciprocalConditionNumber();
        if (!(reciprocal > 1e-10))
        {
            throw new InvalidOperationException("Ill-conditioned precision.");
        }

        if (verify)
        {
            var error = _groups ? CheckGroups(point, precision) : CheckPrecision(point, precision);
            if (_groups)
            {
                // The group model lacks the strict concavity of the fixed effect examples.
                foreach (var logSpread in new[] { -2.0, 1.0 })
                {
                    var start = new double[d];
                    start[1] = logSpread;
                    var other = Lbfgs.Minimize(Loss, start, options);
                    if (!other.Converged || other.Point.ToArray().Zip(point, (a, b) => Math.Abs(a - b)).Max() > 1e-4)
                    {
                        throw new InvalidOperationException("The group mode did not reproduce.");
                    }
                }
            }

            Console.WriteLine($"Mode evaluations {fit.Evaluations}, gradient norm {fit.GradientNorm:G4}, " +
                $"curvature evaluations {2 * d}, reciprocal condition {reciprocal:G4}, max precision error {error:G4}");
        }

        return (fit, factor);
    }

    // Independent check against X' diag(p(1-p)) X + I/4 outside the timer.
    private double CheckPrecision(double[] point, double[] precision)
    {
        var d = _columns;
        var exact = new double[d * d];
        for (var i = 0; i < d; i++)
        {
            exact[i * d + i] = 0.25;
        }

        for (var offset = 0; offset < _training.Length; offset += d)
        {
            var x = _training.AsSpan(offset, d);
            var p = Sigmoid(Dot(x, point));
            for (var i = 0; i < d; i++)
            {
                for (var j = 0; j < d; j++)
                {
                    exact[i * d + j] += p * (1 - p) * x[i] * x[j];
                }
            }
        }

        var error = exact.Zip(precision, (a, b) => Math.Abs(a - b)).Max();
        return error < 1e-6 ? error : throw new InvalidOperationException("Incorrect curvature.");
    }

    private void DrawGaussian(double[] draws, int seed)
    {
        var (mode, factor) = FitGaussian(verify: false);
        NormalDistribution.Standard.Sample(draws, new Philox(seed + 1000));
        for (var i = 0; i < draws.Length; i += _columns)
        {
            var draw = draws.AsSpan(i, _columns);
            factor.SolveLower(draw, draw, transpose: true);
            for (var j = 0; j < _columns; j++)
            {
                draw[j] += mode.Point.Span[j];
            }
        }
    }

    // Integrate the Gaussian projection to separate approximation error from finite draw error.
    internal Prediction Integrated(bool verify)
    {
        var (mode, factor) = FitGaussian(verify);
        var result = new Prediction();
        var solved = new double[_columns];
        var tail = NormalDistribution.Standard.Quantile(0.95);
        for (var i = 0; i < TestRows; i++)
        {
            var row = _test.AsSpan(i * _columns, _columns);
            var center = Dot(row, mode.Point.Span);
            factor.SolveLower(row, solved);
            var sd = Math.Sqrt(Dot(solved, solved));
            result.Bounds[2 * i] = Sigmoid(center - tail * sd);
            result.Bounds[2 * i + 1] = Sigmoid(center + tail * sd);
            const int Panels = 256;
            for (var j = 0; j <= Panels; j++)
            {
                var z = 20.0 * j / Panels - 10;
                var weight = j is 0 or Panels ? 1 : j % 2 == 0 ? 2 : 4;
                result.Means[i] += weight * NormalDistribution.Standard.Density(z) * Sigmoid(center + sd * z);
            }

            result.Means[i] *= 20.0 / (3 * Panels);
        }

        return result;
    }

    internal sealed class Prediction(int rows = TestRows)
    {
        internal double[] Means { get; } = new double[rows];
        internal double[] Bounds { get; } = new double[2 * rows];
        internal double NewGroupTail { get; set; }
    }

    internal sealed record Run(Prediction Prediction, double FitMs, double MeansMs, double IntervalsMs,
        NutsSample? Sample);

    internal IEnumerable<(int Seed, bool Gaussian, Run Result)> TimedPairs(int chains, int draws)
    {
        // Give the JIT time to optimize both methods before timing the paired runs.
        foreach (var laplace in new[] { false, true })
        {
            var start = Stopwatch.GetTimestamp();
            do
            {
                Measure(laplace, chains, draws, draws, 2);
            }
            while (Stopwatch.GetElapsedTime(start).TotalSeconds < 1.5);
        }

        for (var seed = 3; seed <= 10; seed++)
        {
            foreach (var laplace in new[] { seed % 2 == 0, seed % 2 != 0 })
            {
                yield return (seed, laplace, Measure(laplace, chains, draws, draws, seed));
            }
        }
    }

    internal Run Measure(bool laplace, int chains, int warmup, int retained, int seed, bool newGroup = true)
    {
        var start = Stopwatch.GetTimestamp();
        var count = chains * retained;
        var draws = new double[count * _columns];
        NutsSample? sample = null;
        if (laplace)
        {
            DrawGaussian(draws, seed);
        }
        else
        {
            sample = NutsSampler.Sample(_target, new NutsOptions((ulong)seed)
            {
                Chains = chains,
                Warmup = warmup,
                Draws = retained,
                MaxDegreeOfParallelism = chains,
                TargetAcceptance = _groups ? 0.99 : 0.8,
            });
            sample.CopyDrawsTo(new TensorSpan<double>(draws, [chains, retained, _columns]));
        }

        var fit = Stopwatch.GetTimestamp();
        var prediction = _groups ? PredictGroups(draws, new Philox(seed + 2000), out var means, newGroup)
            : Predict(draws, out means);
        var end = Stopwatch.GetTimestamp();
        return new Run(prediction, Stopwatch.GetElapsedTime(start, fit).TotalMilliseconds,
            Stopwatch.GetElapsedTime(start, means).TotalMilliseconds,
            Stopwatch.GetElapsedTime(start, end).TotalMilliseconds, sample);
    }

    private Prediction Predict(ReadOnlySpan<double> draws, out long means)
    {
        var count = draws.Length / _columns;
        var result = new Prediction();
        var probabilities = new double[count * TestRows];
        for (var i = 0; i < TestRows; i++)
        {
            var x = _test.AsSpan(i * _columns, _columns);
            var sum = 0.0;
            for (var j = 0; j < count; j++)
            {
                var p = Sigmoid(Dot(x, draws.Slice(j * _columns, _columns)));
                probabilities[i * count + j] = p;
                sum += p;
            }

            result.Means[i] = sum / count;
        }

        means = Stopwatch.GetTimestamp();
        Intervals(result, probabilities, count);
        return result;
    }

    private static void Intervals(Prediction result, double[] probabilities, int count)
    {
        for (var i = 0; i < result.Means.Length; i++)
        {
            var values = probabilities.AsSpan(i * count, count);
            values.Sort();
            result.Bounds[2 * i] = Quantile(values, 0.05);
            result.Bounds[2 * i + 1] = Quantile(values, 0.95);
        }
    }

    private static double Quantile(ReadOnlySpan<double> sorted, double probability)
    {
        var index = probability * (sorted.Length - 1);
        var low = (int)index;
        return sorted[low] + (index - low) * (sorted[low + 1] - sorted[low]);
    }

    internal double[] Scores(Prediction prediction, Prediction reference)
    {
        var rows = _groups ? s_trials.Length : TestRows;
        var errors = prediction.Means.Zip(reference.Means, (x, y) => Math.Abs(x - y)).Take(rows).ToArray();
        var bounds = prediction.Bounds.Zip(reference.Bounds, (x, y) => Math.Abs(x - y))
            .Take(2 * rows).Order().ToArray();
        if (_groups)
        {
            return [errors.Average(), errors.Max(), Quantile(bounds, 0.95)];
        }

        var loss = prediction.Means.Zip(_observed, (p, y) => -Math.Log(y == 1 ? p : 1 - p)).Average();
        var brier = prediction.Means.Zip(_observed, (p, y) => (p - y) * (p - y)).Average();
        return [errors.Average(), errors.Max(), Quantile(bounds, 0.95), loss, brier];
    }

    internal Prediction Reference()
    {
        const int Retained = 8000;
        var run = Measure(false, 4, 1000, Retained, 20261227);
        var sample = run.Sample!;
        var draws = new double[4 * Retained * _columns];
        sample.CopyDrawsTo(new TensorSpan<double>(draws, [4, Retained, _columns]));
        var left = Predict(draws.AsSpan(0, draws.Length / 2), out _);
        var right = Predict(draws.AsSpan(draws.Length / 2), out _);
        Console.WriteLine($"Reference {Report.Values(Report.Diagnostics(sample))}");
        Console.WriteLine($"Reference halves {Report.Values(Scores(left, right))}");
        return run.Prediction;
    }
}
