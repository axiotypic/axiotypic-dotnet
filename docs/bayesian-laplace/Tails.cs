// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace LogisticComparison;

internal sealed partial class Logistic
{
    private delegate double LogTarget(ReadOnlySpan<double> point, Span<double> gradient);

    private readonly record struct Departures(double Two, double Three, double Even, double Recovery, double Far)
    {
        internal bool Warn => Math.Max(Two, Three) >= Math.Log(1.25) || Recovery > 1e-6;
        internal bool Paired => Even >= Math.Log(1.25) || Recovery > 1e-6;
        internal bool Extended => Paired || Far > 1e-6;
        internal string Fields => $"{Two:G9},{Three:G9},{Even:G9},{Recovery:G9},{(Warn ? 1 : 0)}";
    }

    // Test the log target relative to its peak. The gradient comes from the same call.
    private static Departures Inspect(double[] mode, CholeskyFactorization factor, LogTarget target,
        double[]? projection = null, bool pairedOnly = false)
    {
        var d = mode.Length;
        var gradient = new double[d];
        var point = new double[d];
        var peak = target(mode, gradient);
        var direction = new double[d];
        var two = 0.0;
        var three = 0.0;
        var even = 0.0;
        var recovery = double.NegativeInfinity;
        var far = double.NegativeInfinity;
        for (var j = 0; j < d; j++)
        {
            Array.Clear(direction);
            direction[j] = 1;
            factor.SolveLower(direction, direction, transpose: true);
            CheckLine();
        }

        if (projection is not null)
        {
            // One standard deviation in the requested linear prediction.
            factor.Solve(projection, direction);
            var scale = Math.Sqrt(Dot(projection, direction));
            for (var i = 0; i < d; i++)
            {
                direction[i] /= scale;
            }

            CheckLine();
        }

        return new Departures(two, three, even, recovery, far);

        void CheckLine()
        {
            var left = Side(-1);
            var right = Side(1);
            even = Math.Max(even, Math.Abs((left + right) / 2));
        }

        double Side(int sign)
        {
            if (!pairedOnly)
            {
                two = Math.Max(two, Math.Abs(At(2 * sign) + 2));
            }

            var residual = At(3 * sign) + 4.5;
            three = Math.Max(three, Math.Abs(residual));
            var slope = Dot(gradient, direction);
            At(8 * sign);
            var outer = Dot(gradient, direction);
            recovery = Math.Max(recovery, sign * (outer - slope));
            if (!pairedOnly)
            {
                At(16 * sign);
                far = Math.Max(far, sign * (Dot(gradient, direction) - outer));
            }

            return residual;
        }

        double At(int distance)
        {
            for (var i = 0; i < d; i++)
            {
                point[i] = mode[i] + distance * direction[i];
            }

            var delta = target(point, gradient) - peak;
            if (!double.IsFinite(delta) || !double.IsFinite(Dot(gradient, direction)))
            {
                throw new InvalidOperationException("Nonfinite tail probe.");
            }

            return delta;
        }
    }

    internal static void ModelTails()
    {
        var warm = new Logistic(TestRows, 6);
        var start = Stopwatch.GetTimestamp();
        do
        {
            warm.TimeProbes();
        }
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < 1.5);

        Console.WriteLine(string.Join(',', "case", "data_seed", "residual_2", "residual_3", "even_3",
            "slope_recovery", "warning", "paired_ms", "paired", "slope_recovery_16", "extended"));
        foreach (var (model, name, seed) in Benchmarks())
        {
            var (values, elapsed) = model.TimeProbes();
            Console.WriteLine($"{name},{seed},{values.Fields},{elapsed:F5},{(values.Paired ? 1 : 0)}," +
                $"{values.Far:G9},{(values.Extended ? 1 : 0)}");
        }
    }

    private (Departures Values, double Elapsed) TimeProbes()
    {
        var (fit, factor) = FitGaussian(verify: false);
        var mode = fit.Point.ToArray();
        var workspace = new double[_target.WorkspaceLength];
        double Target(ReadOnlySpan<double> point, Span<double> gradient) =>
            _target.Evaluate(point, gradient, workspace);

        var values = Inspect(mode, factor, Target);
        var elapsed = new double[8];
        for (var i = 0; i < elapsed.Length; i++)
        {
            var start = Stopwatch.GetTimestamp();
            var repeat = Inspect(mode, factor, Target, pairedOnly: true);
            elapsed[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (repeat.Even != values.Even || repeat.Recovery != values.Recovery)
            {
                throw new InvalidOperationException("Tail probes did not repeat.");
            }
        }

        return (values, Stats.Median<double>(elapsed));
    }

    // Give the analytic cases a known marginal along one direction, with independent
    // standard normals in its orthogonal complement. Only scoring uses the exact CDF.
    private readonly record struct Marginal(double Log, double Slope, double Precision);

    internal static void Tails()
    {
        Console.WriteLine(string.Join(',', "family", "setting", "dimensions", "residual_2", "residual_3",
            "even_3", "slope_recovery", "warning", "with_projection", "lower_5", "upper_5", "lower_1",
            "upper_1", "inaccurate", "paired", "paired_projection", "extended", "extended_projection"));
        Mixture("normal", "standard", 1, (1, 0, 1));
        foreach (var a in new[] { 0.5, 1, 2, 4, 8, 16, 32, 64 })
        {
            var beta = new BetaDistribution(a, a);
            EvaluateCase("beta", $"{a}", 1, x =>
            {
                var p = Sigmoid(x);
                return new Marginal(a * (x - 2 * Math.Log(1 + Math.Exp(x))), a * (1 - 2 * p), 2 * a * p * (1 - p));
            }, x => beta.CumulativeProbability(Sigmoid(x)));
        }

        foreach (var nu in new[] { 3, 5, 10, 20, 40, 60, 80, 100, 200 })
        {
            var student = new StudentTDistribution(nu);
            EvaluateCase("student", $"{nu}", 1, x =>
            {
                var denom = nu + x * x;
                return new Marginal(student.LogDensity(x), -(nu + 1) * x / denom,
                    (nu + 1) * (nu - x * x) / (denom * denom));
            }, student.CumulativeProbability);
        }

        foreach (var offset in new[] { 0.3, 0.5, 0.7, 0.9 })
        {
            Mixture("overlapping", $"{offset}", 1, (0.5, -offset, 1), (0.5, offset, 1));
        }

        foreach (var scale in new[] { 5, 20 })
        {
            foreach (var w in new[] { 0.001, 0.01, 0.05, 0.2 })
            {
                Mixture("broad", $"{scale}/{w}", 1, (1 - w, 0, 1), (w, 0, scale));
            }
        }

        foreach (var distance in new[] { 4, 6, 8, 12, 16, 20 })
        {
            foreach (var weight in new[] { 0.01, 0.5 })
            {
                Mixture("two", $"{distance}/{weight}", 1, (1 - weight, 0, 1), (weight, distance, 1));
            }

            foreach (var weight in new[] { 0.001, 0.1 })
            {
                foreach (var dimensions in new[] { 1, 6 })
                {
                    Mixture("satellites", $"{distance}/{weight}", dimensions,
                        (1 - weight, 0, 1), (weight / 2, -distance, 1), (weight / 2, distance, 1));
                }
            }
        }

        // Additional challenges for the extended search. A narrow peak can lie entirely between probes.
        foreach (var distance in new[] { 5, 8, 10, 14, 16, 40 })
        {
            var sd = distance == 40 ? 1 : 0.1;
            Mixture("challenge", $"{distance}/{sd}", 1, (0.9, 0, 1), (0.05, -distance, sd), (0.05, distance, sd));
        }
    }

    private static void Mixture(string family, string setting, int dimensions,
        params (double Weight, double Mean, double Sd)[] components)
    {
        Marginal Density(double x)
        {
            var value = 0.0;
            var first = 0.0;
            var second = 0.0;
            foreach (var (weight, mean, sd) in components)
            {
                var z = (x - mean) / sd;
                var mass = weight * NormalDistribution.Standard.Density(z) / sd;
                value += mass;
                first -= mass * z / sd;
                second += mass * (z * z - 1) / (sd * sd);
            }

            var slope = first / value;
            return new Marginal(Math.Log(value), slope, slope * slope - second / value);
        }

        EvaluateCase(family, setting, dimensions, Density, x => components.Sum(c =>
            c.Weight * NormalDistribution.Standard.CumulativeProbability((x - c.Mean) / c.Sd)));
    }

    private static void EvaluateCase(string family, string setting, int d, Func<double, Marginal> density,
        Func<double, double> cdf)
    {
        var center = 0.0;
        for (var i = 0; i < 12; i++)
        {
            var state = density(center);
            center += state.Slope / state.Precision;
        }

        var peak = density(center);
        if (!(Math.Abs(peak.Slope) < 1e-10 && peak.Precision > 0))
        {
            throw new InvalidOperationException("Expected a local maximum.");
        }

        var axis = Enumerable.Repeat(1 / Math.Sqrt(d), d).ToArray();
        var mode = axis.Select(x => center * x).ToArray();
        var matrix = Enumerable.Repeat((peak.Precision - 1) / d, d * d).ToArray();
        for (var i = 0; i < d; i++)
        {
            matrix[i * d + i]++;
        }

        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [d, d]));
        var axes = Inspect(mode, factor, Target);
        var projected = d == 1 ? axes : Inspect(mode, factor, Target, axis);
        var (low, high) = TailsAt(0.05);
        var (lower, upper) = TailsAt(0.01);
        var bad = Math.Max(Math.Abs(low - 0.05), Math.Abs(high - 0.05)) >= 0.01
            || Math.Max(Math.Abs(lower - 0.01), Math.Abs(upper - 0.01)) >= 0.002;
        Console.WriteLine($"{family},{setting},{d},{axes.Fields},{(projected.Warn ? 1 : 0)}," +
            $"{low:G9},{high:G9},{lower:G9},{upper:G9},{(bad ? 1 : 0)}," +
            $"{(axes.Paired ? 1 : 0)},{(projected.Paired ? 1 : 0)}," +
            $"{(axes.Extended ? 1 : 0)},{(projected.Extended ? 1 : 0)}");

        double Target(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var x = Dot(axis, point);
            var shape = density(x);
            for (var i = 0; i < d; i++)
            {
                gradient[i] = axis[i] * (shape.Slope + x) - point[i];
            }

            return shape.Log - 0.5 * (Dot(point, point) - x * x);
        }

        (double Low, double High) TailsAt(double probability)
        {
            var width = NormalDistribution.Standard.UpperQuantile(probability) / Math.Sqrt(peak.Precision);
            var low = cdf(center - width);
            var high = 1 - cdf(center + width);
            if (!(low >= 0 && high >= 0 && low + high <= 1))
            {
                throw new InvalidOperationException("Invalid reference probabilities.");
            }

            return (low, high);
        }
    }
}
