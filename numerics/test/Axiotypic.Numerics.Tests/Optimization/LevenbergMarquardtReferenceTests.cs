// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Optimization;

public sealed class LevenbergMarquardtReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("levenberg_marquardt.json").GetProperty("cases");

    public static TheoryData<string, bool> Examples
    {
        get
        {
            var data = new TheoryData<string, bool>();
            foreach (var entry in s_cases.EnumerateArray())
            {
                var name = entry.GetProperty("name").GetString()!;
                data.Add(name, true);
                data.Add(name, false);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void BothDerivativeModesMatchSciPyAndNumPy(string name, bool analytic)
    {
        ArgumentNullException.ThrowIfNull(name);
        var example = ReferenceFile.Find(s_cases, name);
        var start = ReferenceFile.Doubles(example.GetProperty("initial"));
        var expected = ReferenceFile.Doubles(example.GetProperty("point"));
        var residuals = ReferenceFile.Doubles(example.GetProperty("residuals"));
        var function = Function(name, example);
        var scratch = new double[start.Length * residuals.Length];
        var options = new LevenbergMarquardtOptions { FunctionTolerance = 1e-14, GradientTolerance = 1e-12 };
        var token = TestContext.Current.CancellationToken;
        var fit = analytic
            ? LevenbergMarquardt.Minimize(function, start, residuals.Length, options, token)
            : LevenbergMarquardt.Minimize((x, r) => function(x, r, scratch), start, residuals.Length, options, token);

        Assert.True(fit.Converged, $"{fit.Status} after {fit.Evaluations} calls, cost {fit.Cost:R}");
        Assert.Equal(example.GetProperty("cost").GetDouble(), fit.Cost, 1e-11);
        Assert.Equal(example.GetProperty("norm").GetDouble(), fit.ResidualNorm, 1e-10);
        AssertVector(expected, fit.Point.Span, 1e-8);
        AssertVector(residuals, fit.Residuals.Span, 1e-8);
        if (example.TryGetProperty("numpy", out var numpy))
        {
            AssertVector(ReferenceFile.Doubles(numpy), fit.Point.Span, 1e-8);
        }

        // Re-evaluate at the returned point to detect stale or rejected residuals.
        var final = new double[residuals.Length];
        function(fit.Point.Span, final, scratch);
        Assert.Equal(final, fit.Residuals.ToArray());
    }

    private static void AssertVector(double[] expected, ReadOnlySpan<double> actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance * Math.Max(1, Math.Abs(expected[i])));
        }
    }

    private static ResidualJacobian Function(string name, JsonElement example)
    {
        if (name.StartsWith("rosenbrock", StringComparison.Ordinal))
        {
            return Rosenbrock;
        }

        var y = ReferenceFile.Doubles(example.GetProperty("y"));
        if (example.TryGetProperty("design", out var array))
        {
            var design = ReferenceFile.Doubles(array);
            return (point, residuals, jacobian) =>
            {
                design.CopyTo(jacobian);
                for (var i = 0; i < y.Length; i++)
                {
                    var error = -y[i];
                    for (var j = 0; j < point.Length; j++)
                    {
                        error += point[j] * design[i * point.Length + j];
                    }

                    residuals[i] = error;
                }
            };
        }

        var x = ReferenceFile.Doubles(example.GetProperty("x"));
        return (point, residuals, jacobian) =>
        {
            for (var i = 0; i < x.Length; i++)
            {
                var row = jacobian.Slice(i * point.Length, point.Length);
                residuals[i] = Curve(name, x[i], point, row) - y[i];
            }
        };
    }

    private static void Rosenbrock(ReadOnlySpan<double> x, Span<double> residuals, Span<double> jacobian)
    {
        jacobian.Clear();
        var n = x.Length;
        for (var i = 0; i < n - 1; i++)
        {
            residuals[i] = 10 * (x[i + 1] - x[i] * x[i]);
            residuals[n - 1 + i] = x[i] - 1;
            jacobian[i * n + i] = -20 * x[i];
            jacobian[i * n + i + 1] = 10;
            jacobian[(n - 1 + i) * n + i] = 1;
        }
    }

    private static double Curve(string name, double t, ReadOnlySpan<double> p, Span<double> row)
    {
        switch (name)
        {
            case "exponential":
                row[0] = Math.Exp(-p[1] * t);
                row[1] = -t * p[0] * row[0];
                row[2] = 1;
                return p[0] * row[0] + p[2];
            case "saturation":
                row[0] = t / (p[1] + t);
                row[1] = -p[0] * row[0] / (p[1] + t);
                return p[0] * row[0];
            case "logistic":
                row[0] = 1 / (1 + Math.Exp(p[1] * (p[2] - t)));
                var derivative = p[0] * row[0] * (1 - row[0]);
                row[1] = (t - p[2]) * derivative;
                row[2] = -p[1] * derivative;
                return p[0] * row[0];
            case "gaussian":
                var z = (t - p[1]) / p[2];
                row[0] = Math.Exp(-z * z);
                row[1] = 2 * z * p[0] * row[0] / p[2];
                row[2] = z * row[1];
                row[3] = 1;
                return p[0] * row[0] + p[3];
            case "damped-cosine":
                var decay = Math.Exp(-p[1] * t);
                row[0] = decay * Math.Cos(p[2] * t);
                row[1] = -t * p[0] * row[0];
                row[2] = -t * p[0] * decay * Math.Sin(p[2] * t);
                return p[0] * row[0];
            default:
                throw new InvalidOperationException();
        }
    }
}
