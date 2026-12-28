// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class LbfgsBenchmarks
{
    private double[] _start = [];

    [Params(2, 32, 128)]
    public int Dimensions { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _start = new double[Dimensions];
        if (!DiagonalQuadratic().Converged || !Rosenbrock().Converged)
        {
            throw new InvalidOperationException("Benchmark objectives must converge.");
        }
    }

    [Benchmark]
    public LbfgsResult DiagonalQuadratic() => Lbfgs.Minimize(Quadratic, _start);

    [Benchmark]
    public LbfgsResult Rosenbrock() => Lbfgs.Minimize(ChainedRosenbrock, _start);

    private static double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
    {
        var sum = 0.0;
        for (var i = 0; i < point.Length; i++)
        {
            var residual = point[i] - 1;
            gradient[i] = (i + 1) * residual;
            sum += residual * gradient[i];
        }

        return sum / 2;
    }

    internal static double ChainedRosenbrock(ReadOnlySpan<double> point, Span<double> gradient)
    {
        var sum = 0.0;
        gradient[0] = 0;
        for (var i = 0; i < point.Length - 1; i++)
        {
            var error = point[i + 1] - point[i] * point[i];
            var shift = point[i] - 1;
            sum += 100 * error * error + shift * shift;
            gradient[i] += 2 * shift - 400 * point[i] * error;
            gradient[i + 1] = 200 * error;
        }

        return sum;
    }
}
