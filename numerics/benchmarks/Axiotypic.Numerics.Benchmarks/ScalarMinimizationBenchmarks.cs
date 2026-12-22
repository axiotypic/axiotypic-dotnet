// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class ScalarMinimizationBenchmarks
{
    private readonly Func<double, double> _quadratic = static x => (x - 2) * (x - 2);
    private readonly Func<double, double> _exponential = static x => Math.Exp(x) + Math.Exp(-2 * x);
    private readonly Func<double, double> _cusp = static x => Math.Abs(x + Math.Sqrt(2));
    private readonly Func<double, double> _endpoint = static x => x;

    [GlobalSetup]
    public void Setup()
    {
        if (!Quadratic().Converged || !Exponential().Converged || !Cusp().Converged || !Endpoint().Converged)
        {
            throw new InvalidOperationException("The scalar minimisation benchmark failed to converge.");
        }
    }

    [Benchmark]
    public ScalarSolverResult Quadratic() => ScalarMinimization.Brent(_quadratic, -8, 10);

    [Benchmark]
    public ScalarSolverResult Exponential() => ScalarMinimization.Brent(_exponential, -12, 5);

    [Benchmark]
    public ScalarSolverResult Cusp() => ScalarMinimization.Brent(_cusp, -7, 40);

    [Benchmark]
    public ScalarSolverResult Endpoint() => ScalarMinimization.Brent(_endpoint, 0, 1);
}
