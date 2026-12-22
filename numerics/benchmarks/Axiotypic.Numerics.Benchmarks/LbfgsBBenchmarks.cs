// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class LbfgsBBenchmarks
{
    private double[] _start = [];
    private double[] _lower = [];
    private double[] _upper = [];

    [Params(2, 32, 128)]
    public int Dimensions { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _start = new double[Dimensions];
        _lower = new double[Dimensions];
        _upper = new double[Dimensions];
        Array.Fill(_lower, -1.5);
        Array.Fill(_upper, 0.75);
        if (!DiagonalQuadratic().Converged || !Rosenbrock().Converged)
        {
            throw new InvalidOperationException("Both constrained searches must converge.");
        }
    }

    [Benchmark]
    public LbfgsBResult DiagonalQuadratic() => LbfgsB.Minimize(Quadratic, _start, _lower, _upper);

    [Benchmark]
    public LbfgsBResult Rosenbrock() => LbfgsB.Minimize(ChainedRosenbrock, _start, _lower, _upper);

    private static double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
    {
        var cost = 0.0;
        for (var i = 0; i < point.Length; i++)
        {
            // Half the coordinates attain the upper bound.
            var residual = point[i] - ((i & 1) == 0 ? 1.5 : 0.5);
            gradient[i] = (i + 1) * residual;
            cost += residual * gradient[i];
        }

        return 0.5 * cost;
    }

    private static double ChainedRosenbrock(ReadOnlySpan<double> point, Span<double> gradient)
    {
        var cost = 0.0;
        gradient[0] = 0;
        for (var i = 0; i < point.Length - 1; i++)
        {
            var error = point[i + 1] - point[i] * point[i];
            var shift = point[i] - 1;
            cost += 100 * error * error + shift * shift;
            gradient[i] += 2 * shift - 400 * point[i] * error;
            gradient[i + 1] = 200 * error;
        }

        return cost;
    }
}
